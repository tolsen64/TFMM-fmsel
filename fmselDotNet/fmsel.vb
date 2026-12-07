Imports System.Runtime.InteropServices
Imports System.IO
Imports System.Reflection

Public Module fmsel

    Private FMSelData As sFMSelectorData
    Private _gameVersionRaw As String = ""

    ''' <summary>
    ''' Copies value into a game-owned buffer of bufferSize bytes as a NUL-terminated ANSI string.
    ''' Throws instead of overrunning the buffer (which would corrupt the game's memory).
    ''' </summary>
    Private Sub WriteNativeString(dest As IntPtr, bufferSize As Integer, value As String, what As String)
        If dest = IntPtr.Zero OrElse bufferSize <= 0 Then
            WriteLog($"{what}: no buffer supplied by the game, value not written.")
            Exit Sub
        End If
        Dim bytes As Byte() = System.Text.Encoding.Default.GetBytes(If(value, "") & ChrW(0))
        If bytes.Length > bufferSize Then
            Throw New ArgumentException($"{what} is too long for the game ({bytes.Length - 1} characters, maximum {bufferSize - 1}): {value}")
        End If
        Marshal.Copy(bytes, 0, dest, bytes.Length)
    End Sub

    Public Enum eFMSelReturn
        kSelFMRet_OK = 0        ' run selected FM 'data->sName' (0-len string to run without an FM)
        kSelFMRet_Cancel = -1   ' cancel FM selection And start game As-Is (no FM Or If defined In cam_mod.ini use that)
        kSelFMRet_ExitGame = 1  ' abort And quit game
    End Enum

    <StructLayout(LayoutKind.Sequential, Pack:=4, CharSet:=CharSet.Ansi)>
    Public Structure sFMSelectorData
        Public nStructSize As Integer

        ' const char* owned by the game. Kept as IntPtr so the marshaler never allocates/frees
        ' a replacement string when the struct is copied back to the game.
        Public sGameVersion As IntPtr

        ' supplied initial FM root path (the FM Selector may change this)
        Public sRootPath As IntPtr
        Public nMaxRootLen As Integer

        ' buffer to copy the selected FM name
        Public sName As IntPtr
        Public nMaxNameLen As Integer

        ' set to non-zero when selector Is invoked after game exit (if requested during game start)
        Public bExitedGame As Integer
        ' FM selector should set this to non-zero if it wants to be invoked after game exits (only done for FMs)
        Public bRunAfterGame As Integer

        ' optional list of paths to exclude from mod_path/uber_mod_path in + separated format And Like the config
        ' vars, Or if "*" all Mod paths are excluded (leave buffer empty for no excludes)
        ' the specified exclude paths work as if they had a "*\" wildcard prefix
        Public sModExcludePaths As IntPtr
        Public nMaxModExcludeLen As Integer

        Public sLanguage As IntPtr
        Public nLanguageLen As Integer
        Public bForceLanguage As Integer
    End Structure

    <DllExport(CallingConvention:=CallingConvention.Cdecl, ExportName:="SelectFM")>
    Public Function SelectFM(ByRef data As sFMSelectorData) As Int32
        FMSelData = data
        ' Reset per call: when the game calls back after exiting (Return to TFMM), closing the
        ' window must quit the game, not relaunch the previous mission.
        FMSelReturnValue = eFMSelReturn.kSelFMRet_ExitGame
        _gameVersionRaw = If(Marshal.PtrToStringAnsi(data.sGameVersion), "")
        WriteLog($"SelectFM in : version=""{_gameVersionRaw}"" structSize={data.nStructSize} (ours {Marshal.SizeOf(GetType(sFMSelectorData))}) " &
                 $"root=""{PtrString(data.sRootPath)}"" (max {data.nMaxRootLen}) name=""{PtrString(data.sName)}"" (max {data.nMaxNameLen}) " &
                 $"exitedGame={data.bExitedGame} runAfter={data.bRunAfterGame} gamePath=""{GamePath}""")

        ' Our form must be opened in a separate thread set to Single-Threaded Apartment state.
        ' this is necessary for common dialogs and DragDrop operations to function.
        With New Threading.Thread(AddressOf ShowMainWindow)
            .SetApartmentState(Threading.ApartmentState.STA)
            .Start()
            .Join()  'blocks the calling thread until thd exits.
        End With

        data = FMSelData
        WriteLog($"SelectFM out: return={CInt(FMSelReturnValue)} ({FMSelReturnValue}) root=""{PtrString(data.sRootPath)}"" name=""{PtrString(data.sName)}"" " &
                 $"runAfter={data.bRunAfterGame} modExclude=""{PtrString(data.sModExcludePaths)}"" language=""{PtrString(data.sLanguage)}""")
        Return FMSelReturnValue
    End Function

    Private Function PtrString(p As IntPtr) As String
        Return If(p = IntPtr.Zero, "<null>", Marshal.PtrToStringAnsi(p))
    End Function

    Private _handlersInstalled As Boolean = False

    Private Sub ShowMainWindow()
        If Not _handlersInstalled Then
            ' This is necessary when our DLL is not installed in the same folder as the game.
            If AppPath <> GamePath Then
                AddHandler AppDomain.CurrentDomain.AssemblyResolve, AddressOf CurrentDomain_AssemblyResolve
            End If
            ' Log anything that escapes, instead of the game silently disappearing.
            AddHandler AppDomain.CurrentDomain.UnhandledException, AddressOf CurrentDomain_UnhandledException
            AddHandler System.Windows.Forms.Application.ThreadException, AddressOf Application_ThreadException
            _handlersInstalled = True
        End If

        ' Route UI-thread exceptions (incl. Async Sub event handlers) to Application_ThreadException
        ' so a bug cancels that one action instead of taking the game down.
        Try
            System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.CatchException, True)
        Catch ex As InvalidOperationException
            WriteLog("SetUnhandledExceptionMode: " & ex.Message)
        End Try

        With New frmMain
            .ShowDialog()
        End With
    End Sub

    Private Sub Application_ThreadException(sender As Object, e As Threading.ThreadExceptionEventArgs)
        WriteLog("Unhandled UI exception: " & e.Exception.ToString)
        MsgBox("TFMM hit an unexpected error and that action was cancelled." & vbCrLf & vbCrLf &
               e.Exception.GetBaseException.Message & vbCrLf & vbCrLf &
               "Details were written to the Logs folder.", MsgBoxStyle.Exclamation, "TFMM")
    End Sub

    Private Function CurrentDomain_AssemblyResolve(sender As Object, args As ResolveEventArgs) As Assembly
        Dim AssemblyName As String = Path.Combine(AppPath, args.Name.Split(","c)(0) & ".dll")
        Dim fi As New FileInfo(AssemblyName)
        If fi.Exists Then
            Return Assembly.LoadFrom(AssemblyName)
        Else
            Return Nothing
        End If
    End Function

    Private Sub CurrentDomain_UnhandledException(sender As Object, e As UnhandledExceptionEventArgs)
        Dim ex As Exception = TryCast(e.ExceptionObject, Exception)
        WriteLog("Unhandled exception (IsTerminating=" & e.IsTerminating & "): " & If(ex IsNot Nothing, ex.ToString, CStr(e.ExceptionObject)))
        If e.IsTerminating AndAlso ex IsNot Nothing Then
            MsgBox("TFMM crashed and the game has to close." & vbCrLf & vbCrLf &
                   ex.GetBaseException.Message & vbCrLf & vbCrLf &
                   "Details were written to the Logs folder.", MsgBoxStyle.Critical, "TFMM")
        End If
    End Sub

#Region "Properties"

    ''' <summary>
    ''' Returns the path of this dll.
    ''' </summary>
    ''' <returns></returns>
    Public ReadOnly Property AppPath As String
        Get
            Return My.Application.Info.DirectoryPath
        End Get
    End Property

    ''' <summary>
    ''' Returns the path of the currently running game.
    ''' </summary>
    ''' <returns></returns>
    Public ReadOnly Property GamePath As String
        Get
            Return AppDomain.CurrentDomain.BaseDirectory
        End Get
    End Property

    ''' <summary>
    ''' 0 = Run selected fan mission. 1 = abort game and quit. -1 = Cancel fan mission and run original missions.
    ''' </summary>
    ''' <returns></returns>
    Public Property FMSelReturnValue As eFMSelReturn = eFMSelReturn.kSelFMRet_ExitGame

    Public Property SelectedFM As String
        Get
            Return Marshal.PtrToStringAnsi(FMSelData.sName)
        End Get
        Set(value As String)
            WriteNativeString(FMSelData.sName, FMSelData.nMaxNameLen, value, "Mission folder name")
        End Set
    End Property

    ''' <summary>
    ''' The game version as it is supplied from the game.
    ''' </summary>
    ''' <returns></returns>
    Public ReadOnly Property GameVersionRaw As String
        Get
            Return _gameVersionRaw
        End Get
    End Property

    ''' <summary>
    ''' The game version string.
    ''' </summary>
    ''' <returns></returns>
    Public ReadOnly Property GameVersion As String
        Get
            If _gameVersionRaw.StartsWith("System Shock 2") Then
                Return "SS2"
            ElseIf _gameVersionRaw.StartsWith("Thief 3") Then
                Return "T3"
            ElseIf _gameVersionRaw.StartsWith("Thief 2") Then
                If File.Exists(Path.Combine(GamePath, "DARKINST.CFG")) Then
                    Return "T2"
                Else
                    Return "T1"
                End If
            Else
                Return "Unk"
            End If
        End Get
    End Property

    ''' <summary>
    ''' The Game Name, of course.
    ''' </summary>
    ''' <returns></returns>
    Public ReadOnly Property GameName As String
        Get
            Select Case GameVersion
                Case "SS2" : GameName = "System Shock 2"
                Case "T1" : GameName = "Thief 1/Gold"
                Case "T2" : GameName = "Thief 2"
                Case "T3" : GameName = "Thief 3"
                Case Else : GameName = "Unk"
            End Select
        End Get
    End Property

    ''' <summary>
    ''' The fan mission root path.
    ''' </summary>
    ''' <returns></returns>
    Public Property FMRootPath As String
        Get
            If Not IsDebug Then
                Dim s = Marshal.PtrToStringAnsi(FMSelData.sRootPath).Trim
                If s = "" Then Return Path.Combine(GamePath, "FMs")
                If s.StartsWith(".") Then Return Path.Combine(GamePath, s.TrimStart("."c))
                If Not s.Contains(":") Then Return Path.Combine(GamePath, s)
                Return s
            Else
                Return ""
            End If
        End Get
        Set(value As String)
            If Not IsDebug Then
                WriteNativeString(FMSelData.sRootPath, FMSelData.nMaxRootLen, value, "FM root path")
            End If
        End Set
    End Property

    ''' <summary>
    ''' Maximum length allowed in FMRootPath property.
    ''' </summary>
    ''' <returns></returns>
    Public ReadOnly Property FMRootPathMaxLen As Integer
        Get
            Return FMSelData.nMaxRootLen
        End Get
    End Property

    ''' <summary>
    ''' The selected fan mission folder name.
    ''' </summary>
    ''' <returns></returns>
    Public Property FMFolderName As String
        Get
            Return Marshal.PtrToStringAnsi(FMSelData.sName)
        End Get
        Set(value As String)
            WriteNativeString(FMSelData.sName, FMSelData.nMaxNameLen, value, "Mission folder name")
        End Set
    End Property

    ''' <summary>
    ''' Maximum length allowed in FMFolderName property.
    ''' </summary>
    ''' <returns></returns>
    Public ReadOnly Property FMFolderNameMaxLen As Integer
        Get
            Return FMSelData.nMaxNameLen
        End Get
    End Property

    ''' <summary>
    ''' True when Fan Mission Selector is invoked at game exit.
    ''' </summary>
    ''' <returns></returns>
    Public ReadOnly Property GameExited As Boolean
        Get
            Return FMSelData.bExitedGame <> 0
        End Get
    End Property

    ''' <summary>
    ''' True if requesting Fan Mission Selector to be invoked at game exit.
    ''' </summary>
    ''' <returns></returns>
    Public Property RunAfterGameExit As Boolean
        Get
            Return (FMSelData.bRunAfterGame <> 0)
        End Get
        Set(value As Boolean)
            FMSelData.bRunAfterGame = If(value, 1, 0)
        End Set
    End Property

    ''' <summary>
    ''' Optional list of paths to exclude from mod_path/uber_mod_path in '+' delimited format, or '*' if all mod paths are to be excluded, or '' if no excludes.
    ''' </summary>
    ''' <returns></returns>
    Public Property ModExcludePaths As String
        Get
            Return Marshal.PtrToStringAnsi(FMSelData.sModExcludePaths)
        End Get
        Set(value As String)
            WriteNativeString(FMSelData.sModExcludePaths, FMSelData.nMaxModExcludeLen, value, "Mod exclude paths")
        End Set
    End Property

    ''' <summary>
    ''' Maximum length allowed in ModExcludePaths property.
    ''' </summary>
    ''' <returns></returns>
    Public ReadOnly Property ModExcludePathsMaxLength As Integer
        Get
            Return FMSelData.nMaxModExcludeLen
        End Get
    End Property

    ''' <summary>
    ''' The language to use for the fan mission (must be supported by the fan mission). Leave empty if no language resources exist in the fan mission.
    ''' </summary>
    ''' <returns></returns>
    Public Property FMLanguage As String
        Get
            Return Marshal.PtrToStringAnsi(FMSelData.sLanguage)
        End Get
        Set(value As String)
            WriteNativeString(FMSelData.sLanguage, FMSelData.nLanguageLen, value, "FM language")
        End Set
    End Property

    ''' <summary>
    ''' Maximum length allowed in FMLanguage property.
    ''' </summary>
    ''' <returns></returns>
    Public ReadOnly Property FMLanguageMaxLen As Integer
        Get
            Return FMSelData.nLanguageLen
        End Get
    End Property

    ''' <summary>
    ''' True if the language specified by FMLanguage is to be forced even if it differs from the game's current language.
    ''' </summary>
    ''' <returns></returns>
    Public Property ForceFMLanguage As Boolean
        Get
            Return FMSelData.bForceLanguage <> 0
        End Get
        Set(value As Boolean)
            FMSelData.bForceLanguage = If(value, 1, 0)
        End Set
    End Property

    Public Property IsDebug As Boolean = False

#End Region

End Module
