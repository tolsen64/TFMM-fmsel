Imports System.IO
Imports System.Runtime.InteropServices
Imports TFMM

''' <summary>
''' Stand-in for the game. Calls SelectFM exactly the way NewDark / Sneaky Upgrade do, with real
''' native buffers, so the TFMM window can be run and debugged without launching a game.
'''
''' Usage: TFMM_TEST [T1|T2|T3|SS2] ["FM root path"]
'''   T2 is the default. An empty root path means "FMs" under this folder, like the game.
'''
''' Note: TFMM keeps TFMM.cfg, TFMM.db and Logs next to TFMM.dll, i.e. in this bin folder, so this
''' is a sandbox. Copy your real TFMM.cfg and TFMM.db here to test against your own library.
''' </summary>
Module Module1

    ' Buffer sizes handed to SelectFM. NewDark limits FM folder names to 30 characters.
    Private Const RootLen As Integer = 260
    Private Const NameLen As Integer = 31
    Private Const ModExcludeLen As Integer = 1024
    Private Const LanguageLen As Integer = 64

    Private Const DarkInstMarker As String = "; created by TFMM_TEST to simulate Thief 2"

    Sub Main(args As String())
        Dim game As String = If(args.Length > 0, args(0).ToUpperInvariant, "T2")
        Dim rootArg As String = If(args.Length > 1, args(1), "")

        Dim versionText As String
        Select Case game
            Case "SS2" : versionText = "System Shock 2"
            Case "T3" : versionText = "Thief 3"
            Case "T1", "T2" : versionText = "Thief 2"   'NewDark reports both Thief games as "Thief 2"
            Case Else
                Console.WriteLine("Usage: TFMM_TEST [T1|T2|T3|SS2] [""FM root path""]")
                Return
        End Select
        SimulateDarkInst(game)

        Dim data As New sFMSelectorData
        data.nStructSize = Marshal.SizeOf(GetType(sFMSelectorData))
        data.sGameVersion = Marshal.StringToHGlobalAnsi(versionText)
        data.sRootPath = AllocBuffer(rootArg, RootLen) : data.nMaxRootLen = RootLen
        data.sName = AllocBuffer("", NameLen) : data.nMaxNameLen = NameLen
        data.sModExcludePaths = AllocBuffer("", ModExcludeLen) : data.nMaxModExcludeLen = ModExcludeLen
        data.sLanguage = AllocBuffer("", LanguageLen) : data.nLanguageLen = LanguageLen

        Console.WriteLine($"Simulating {game} (""{versionText}""), FM root: {If(rootArg = "", "<game folder>\FMs", rootArg)}")
        Try
            Do
                Dim rc As Integer = SelectFM(data)
                Report(rc, data)

                ' With "Return to TFMM" checked the game calls SelectFM again when it exits.
                If rc = eFMSelReturn.kSelFMRet_OK AndAlso data.bRunAfterGame <> 0 Then
                    Console.Write("Return to TFMM is on. Press Enter to simulate the game exiting, or Q then Enter to stop: ")
                    If Console.ReadLine().Trim.ToUpperInvariant = "Q" Then Exit Do
                    data.bExitedGame = 1
                    data.bRunAfterGame = 0
                Else
                    Exit Do
                End If
            Loop
        Finally
            Marshal.FreeHGlobal(data.sGameVersion)
            Marshal.FreeHGlobal(data.sRootPath)
            Marshal.FreeHGlobal(data.sName)
            Marshal.FreeHGlobal(data.sModExcludePaths)
            Marshal.FreeHGlobal(data.sLanguage)
        End Try

        Console.Write("Done. Press Enter to close.")
        Console.ReadLine()
    End Sub

    ''' <summary>
    ''' TFMM tells T1 from T2 by DARKINST.CFG in the game folder, which here is this exe's folder.
    ''' Only ever deletes a DARKINST.CFG that this program created.
    ''' </summary>
    Private Sub SimulateDarkInst(game As String)
        Dim darkInst As String = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DARKINST.CFG")
        If game = "T2" Then
            If Not File.Exists(darkInst) Then File.WriteAllText(darkInst, DarkInstMarker & vbCrLf)
        ElseIf File.Exists(darkInst) AndAlso File.ReadAllText(darkInst).StartsWith(DarkInstMarker) Then
            File.Delete(darkInst)
        End If
    End Sub

    ''' <summary>
    ''' Zeroed native buffer of the given size, optionally holding an initial NUL-terminated ANSI string.
    ''' </summary>
    Private Function AllocBuffer(initial As String, size As Integer) As IntPtr
        Dim p As IntPtr = Marshal.AllocHGlobal(size)
        Dim bytes(size - 1) As Byte
        Dim text As Byte() = System.Text.Encoding.Default.GetBytes(If(initial, ""))
        Array.Copy(text, bytes, Math.Min(text.Length, size - 1))
        Marshal.Copy(bytes, 0, p, size)
        Return p
    End Function

    Private Sub Report(rc As Integer, data As sFMSelectorData)
        Console.WriteLine()
        Console.WriteLine($"SelectFM returned {rc} ({CType(rc, eFMSelReturn)})")
        Console.WriteLine($"  FM name       : {Marshal.PtrToStringAnsi(data.sName)}")
        Console.WriteLine($"  FM root path  : {Marshal.PtrToStringAnsi(data.sRootPath)}")
        Console.WriteLine($"  Run after game: {data.bRunAfterGame <> 0}")
        Console.WriteLine($"  Mod excludes  : {Marshal.PtrToStringAnsi(data.sModExcludePaths)}")
        Console.WriteLine($"  Language      : {Marshal.PtrToStringAnsi(data.sLanguage)} (forced: {data.bForceLanguage <> 0})")
        Console.WriteLine()
    End Sub

End Module
