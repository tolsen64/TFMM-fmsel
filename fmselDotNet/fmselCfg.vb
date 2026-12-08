Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Linq

Module fmselCfg

    Public cfgFile As String = Path.Combine(AppPath, "TFMM.cfg")
    Public lstFMDirs As New List(Of String)
    Public OpenMissionNotesDefault As Boolean = False
    Public ReturnToTFMMDefault As Boolean = False
    Public MaxCashDefault As Boolean = False
    Public ViewAllMissions As Boolean = False
    Public SS2GameExe As String = ""
    Public T1GameExe As String = ""
    Public T2GameExe As String = ""
    Public T3GameExe As String = ""
    ' Folders the missions are unzipped into, per game. Blank = the game's fm_path.
    Public SS2InstallDir As String = ""
    Public T1InstallDir As String = ""
    Public T2InstallDir As String = ""
    Public T3InstallDir As String = ""
    ' Where SneakyOptions.ini is, once found or picked by the user (Sneaky Upgrade can relocate it).
    Public SneakyOptionsPath As String = ""

    ''' <summary>
    ''' Folder this game's missions are unzipped into and played from: the one set in Settings,
    ''' or the game's own fm_path when that's blank.
    ''' </summary>
    Public ReadOnly Property InstallRoot As String
        Get
            Dim configured As String = InstallDirSetting
            Return If(configured <> "", configured, FMRootPath)
        End Get
    End Property

    ''' <summary>
    ''' The install folder set in Settings for the running game, or "" if none.
    ''' </summary>
    Public ReadOnly Property InstallDirSetting As String
        Get
            Select Case GameVersion
                Case "SS2" : Return SS2InstallDir.Trim
                Case "T1" : Return T1InstallDir.Trim
                Case "T2" : Return T2InstallDir.Trim
                Case "T3" : Return T3InstallDir.Trim
                Case Else : Return ""
            End Select
        End Get
    End Property

    Public Sub SaveFMSelCfg()
        If File.Exists(cfgFile) Then File.Delete(cfgFile)
        Using sw As New StreamWriter(cfgFile)
            sw.WriteLine("OpenMissionNotesDefault=" & OpenMissionNotesDefault)
            sw.WriteLine("ReturnToTFMMDefault=" & ReturnToTFMMDefault)
            sw.WriteLine("MaxCashDefault=" & MaxCashDefault)
            sw.WriteLine("ViewAllMissions=" & ViewAllMissions)
            sw.WriteLine("SS2GameExe=" & SS2GameExe)
            sw.WriteLine("T1GameExe=" & T1GameExe)
            sw.WriteLine("T2GameExe=" & T2GameExe)
            sw.WriteLine("T3GameExe=" & T3GameExe)
            sw.WriteLine("SS2InstallDir=" & SS2InstallDir)
            sw.WriteLine("T1InstallDir=" & T1InstallDir)
            sw.WriteLine("T2InstallDir=" & T2InstallDir)
            sw.WriteLine("T3InstallDir=" & T3InstallDir)
            sw.WriteLine("SneakyOptionsPath=" & SneakyOptionsPath)
            For Each s As String In lstFMDirs
                sw.WriteLine("FMDir=" & s)
            Next
            sw.Close()
        End Using
        LoadFMSelCfg()
    End Sub

    Public Sub LoadFMSelCfg()
        lstFMDirs.Clear()
        If File.Exists(cfgFile) Then
            Using sr As New StreamReader(cfgFile)
                Do Until sr.EndOfStream
                    Dim s As String() = sr.ReadLine.Split(New Char() {"="c}, 2)    'paths may contain "="
                    If s.Length > 1 Then
                        Select Case s(0)
                            Case "OpenMissionNotesDefault" : OpenMissionNotesDefault = CBool(s(1))
                            Case "ReturnToTFMMDefault" : ReturnToTFMMDefault = CBool(s(1))
                            Case "MaxCashDefault" : MaxCashDefault = CBool(s(1))
                            Case "ViewAllMissions" : ViewAllMissions = CBool(s(1))
                            Case "SS2GameExe" : SS2GameExe = CStr(s(1))
                            Case "T1GameExe" : T1GameExe = CStr(s(1))
                            Case "T2GameExe" : T2GameExe = CStr(s(1))
                            Case "T3GameExe" : T3GameExe = CStr(s(1))
                            Case "SS2InstallDir" : SS2InstallDir = CStr(s(1))
                            Case "T1InstallDir" : T1InstallDir = CStr(s(1))
                            Case "T2InstallDir" : T2InstallDir = CStr(s(1))
                            Case "T3InstallDir" : T3InstallDir = CStr(s(1))
                            Case "SneakyOptionsPath" : SneakyOptionsPath = CStr(s(1))
                            Case "FMDir" : lstFMDirs.Add(s(1))
                        End Select
                    End If
                Loop
            End Using
        End If
    End Sub

    ''' <summary>
    ''' True if both paths name the same folder (case-insensitive, trailing slashes ignored).
    ''' </summary>
    Public Function SameFolder(a As String, b As String) As Boolean
        Try
            Return String.Equals(Path.GetFullPath(a).TrimEnd("\"c, "/"c), Path.GetFullPath(b).TrimEnd("\"c, "/"c), StringComparison.OrdinalIgnoreCase)
        Catch
            Return String.Equals(If(a, "").Trim.TrimEnd("\"c), If(b, "").Trim.TrimEnd("\"c), StringComparison.OrdinalIgnoreCase)
        End Try
    End Function

    ''' <summary>
    ''' True when an install folder is set in Settings but the running game's own FM folder
    ''' (fm_path, as the game reported it) is somewhere else. TFMM hands its folder back at launch,
    ''' but some NewDark builds ignore that (seen: Thief Gold 1.27 and SS2 2.48 ignore it, Thief 2
    ''' 1.26 honours it) and then start the original missions because the FM isn't in fm_path.
    ''' </summary>
    Public ReadOnly Property FmPathMismatch As Boolean
        Get
            Dim dir As String = InstallDirSetting
            Return dir <> "" AndAlso Not SameFolder(dir, FMRootPath)
        End Get
    End Property

    ''' <summary>
    ''' cam_mod.ini of the running game (NewDark games only).
    ''' </summary>
    Public ReadOnly Property CamModIniPath As String
        Get
            Return Path.Combine(GamePath, "cam_mod.ini")
        End Get
    End Property

    ''' <summary>
    ''' Sets fm_path in the running game's cam_mod.ini, so the game itself looks for FMs in newPath.
    ''' The first change backs the file up as cam_mod.ini.tfmm.bak. Replaces the active fm_path line
    ''' (extra active ones are commented out), or adds one after the commented ";fm_path" example.
    ''' Takes effect the next time the game starts.
    ''' </summary>
    Public Sub SetCamModFmPath(newPath As String)
        Dim ini As String = CamModIniPath
        If Not File.Exists(ini) Then Throw New FileNotFoundException("cam_mod.ini was not found in the game folder.", ini)
        Dim bak As String = ini & ".tfmm.bak"
        If Not File.Exists(bak) Then File.Copy(ini, bak)

        Dim enc As Encoding = Encoding.Default      'cam_mod.ini is plain ANSI text
        Dim lines As New List(Of String)(File.ReadAllLines(ini, enc))
        Dim active As New Regex("^\s*fm_path(\s|$)", RegexOptions.IgnoreCase)
        Dim example As New Regex("^\s*;\s*fm_path(\s|$)", RegexOptions.IgnoreCase)
        Dim newLine As String = "fm_path " & newPath
        Dim replaced As Boolean = False
        For i As Integer = 0 To lines.Count - 1
            If active.IsMatch(lines(i)) Then
                If Not replaced Then
                    lines(i) = newLine
                    replaced = True
                Else
                    lines(i) = ";" & lines(i) & "    ; disabled by TFMM"
                End If
            End If
        Next
        If Not replaced Then
            Dim at As Integer = lines.FindLastIndex(Function(l) example.IsMatch(l))
            If at >= 0 Then
                lines.Insert(at + 1, newLine)
            Else
                lines.Add(newLine)
            End If
        End If
        File.WriteAllLines(ini, lines, enc)
        WriteLog("cam_mod.ini updated: " & ini & " -> " & newLine)
    End Sub

    ''' <summary>
    ''' Thief 3 (Sneaky Upgrade): finds SneakyOptions.ini. Sneaky Upgrade can relocate it (e.g. to
    ''' [saves folder]\Options), so this looks in: the remembered SneakyOptionsPath, next to the game and
    ''' one folder up, Saves\Options under/next to the FM install folder the game reports, Documents\
    ''' Thief - Deadly Shadows, and Sneaky Upgrade's ProgramData/AppData folders. If several exist,
    ''' prefers the one whose [Loader] ExternSelector is this TFMM.dll. Returns "" if none is found.
    ''' </summary>
    Public Function FindSneakyOptionsIni() As String
        Dim found As New List(Of String)
        Dim addIfExists As Action(Of String) = Sub(f As String)
                              If f <> "" AndAlso File.Exists(f) AndAlso Not found.Contains(f, StringComparer.OrdinalIgnoreCase) Then found.Add(f)
                          End Sub
        addIfExists(SneakyOptionsPath)
        Dim gameDir As String = GamePath.TrimEnd("\"c)
        addIfExists(Path.Combine(gameDir, "SneakyOptions.ini"))
        Try
            Dim fmRoot As String = FMRootPath.TrimEnd("\"c)
            addIfExists(Path.Combine(fmRoot, "Saves", "Options", "SneakyOptions.ini"))
            addIfExists(Path.Combine(fmRoot, "Options", "SneakyOptions.ini"))
            Dim fmParent As DirectoryInfo = Directory.GetParent(fmRoot)
            If fmParent IsNot Nothing Then
                addIfExists(Path.Combine(fmParent.FullName, "Saves", "Options", "SneakyOptions.ini"))
                addIfExists(Path.Combine(fmParent.FullName, "Options", "SneakyOptions.ini"))
            End If
        Catch ex As Exception
            WriteLog("FindSneakyOptionsIni (install folder): " & ex.Message)
        End Try
        Dim docs As String = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Thief - Deadly Shadows")
        If Directory.Exists(docs) Then
            Try
                For Each f As String In Directory.GetFiles(docs, "SneakyOptions.ini", SearchOption.AllDirectories)
                    addIfExists(f)
                Next
            Catch ex As Exception
                WriteLog("FindSneakyOptionsIni: " & docs & ": " & ex.Message)
            End Try
        End If
        Dim parent As DirectoryInfo = Directory.GetParent(gameDir)
        If parent IsNot Nothing Then addIfExists(Path.Combine(parent.FullName, "SneakyOptions.ini"))
        For Each root As Environment.SpecialFolder In {Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData}
            Dim dir As String = Path.Combine(Environment.GetFolderPath(root), "Thief 3 Sneaky Upgrade")
            If Directory.Exists(dir) Then
                Try
                    For Each f As String In Directory.GetFiles(dir, "SneakyOptions.ini", SearchOption.AllDirectories)
                        addIfExists(f)
                    Next
                Catch ex As Exception
                    WriteLog("FindSneakyOptionsIni: " & dir & ": " & ex.Message)
                End Try
            End If
        Next
        If found.Count = 0 Then Return ""

        Dim me_ As String = System.Reflection.Assembly.GetExecutingAssembly().Location
        For Each f As String In found
            Dim selector As String = ReadIniValue(f, "Loader", "ExternSelector")
            If selector <> "" AndAlso SameFolder(selector, me_) Then Return f
        Next
        Return found(0)
    End Function

    ''' <summary>
    ''' The file that holds the running game's FM folder setting: cam_mod.ini (fm_path) for NewDark
    ''' games, SneakyOptions.ini ([Loader] InstallPath) for Thief 3. "" if it can't be found.
    ''' </summary>
    Public ReadOnly Property GameFmConfigPath As String
        Get
            Return If(GameVersion = "T3", FindSneakyOptionsIni(), CamModIniPath)
        End Get
    End Property

    ''' <summary>Name of the FM folder setting in GameFmConfigPath, for messages.</summary>
    Public ReadOnly Property GameFmSettingName As String
        Get
            Return If(GameVersion = "T3", "[Loader] InstallPath", "fm_path")
        End Get
    End Property

    ''' <summary>
    ''' Points the running game's own FM folder setting at newPath (see GameFmConfigPath).
    ''' Takes effect the next time the game starts.
    ''' </summary>
    Public Sub SetGameFmFolder(newPath As String)
        If GameVersion = "T3" Then
            SetSneakyInstallPath(newPath)
        Else
            SetCamModFmPath(newPath)
        End If
    End Sub

    ''' <summary>
    ''' Sets InstallPath in the [Loader] section of SneakyOptions.ini (not the [Mods] one, which is
    ''' where mods are installed). The first change backs the file up as SneakyOptions.ini.tfmm.bak.
    ''' </summary>
    Public Sub SetSneakyInstallPath(newPath As String)
        Dim ini As String = FindSneakyOptionsIni()
        If ini = "" Then Throw New FileNotFoundException("SneakyOptions.ini was not found (looked next to the game and in the Thief 3 Sneaky Upgrade ProgramData/AppData folders).")
        Dim bak As String = ini & ".tfmm.bak"
        If Not File.Exists(bak) Then File.Copy(ini, bak)

        Dim enc As Encoding = Encoding.Default
        Dim lines As New List(Of String)(File.ReadAllLines(ini, enc))
        Dim section As New Regex("^\s*\[([^\]]+)\]")
        Dim key As New Regex("^\s*InstallPath\s*=", RegexOptions.IgnoreCase)
        Dim newLine As String = "InstallPath=" & newPath
        Dim headerAt As Integer = -1
        Dim inLoader As Boolean = False
        Dim replaced As Boolean = False
        For i As Integer = 0 To lines.Count - 1
            Dim m As Match = section.Match(lines(i))
            If m.Success Then
                inLoader = String.Equals(m.Groups(1).Value.Trim, "Loader", StringComparison.OrdinalIgnoreCase)
                If inLoader Then headerAt = i
            ElseIf inLoader AndAlso key.IsMatch(lines(i)) Then
                lines(i) = newLine
                replaced = True
                Exit For
            End If
        Next
        If Not replaced Then
            If headerAt >= 0 Then
                lines.Insert(headerAt + 1, newLine)
            Else
                lines.Add("")
                lines.Add("[Loader]")
                lines.Add(newLine)
            End If
        End If
        File.WriteAllLines(ini, lines, enc)
        WriteLog("SneakyOptions.ini updated: " & ini & " -> [Loader] " & newLine)
    End Sub

    ''' <summary>
    ''' Reads key from [section] of a simple ini file. "" if missing.
    ''' </summary>
    Public Function ReadIniValue(file As String, sectionName As String, keyName As String) As String
        Dim current As String = ""
        For Each line As String In IO.File.ReadAllLines(file, Encoding.Default)
            Dim t As String = line.Trim
            If t.StartsWith("[") AndAlso t.EndsWith("]") Then
                current = t.Substring(1, t.Length - 2).Trim
            ElseIf String.Equals(current, sectionName, StringComparison.OrdinalIgnoreCase) Then
                Dim eq As Integer = t.IndexOf("="c)
                If eq > 0 AndAlso String.Equals(t.Substring(0, eq).Trim, keyName, StringComparison.OrdinalIgnoreCase) Then Return t.Substring(eq + 1).Trim
            End If
        Next
        Return ""
    End Function

End Module
