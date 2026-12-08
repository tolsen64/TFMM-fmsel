Imports System.Globalization
Imports System.Runtime.CompilerServices
Imports System.IO.Compression
Imports System.IO

Module tfmsGlobals

    Public Enum cols
        id
        Ver
        FileName
        FileSize
        MissionName
        Author
        Released
        Rating
        Completed
        FileTypes
        Directory
        InstallFolder
        Hash
        NewDark
        Scripts
    End Enum

    Private ReadOnly _logLock As New Object

    ''' <summary>
    ''' Folder that holds the daily log files.
    ''' </summary>
    Public ReadOnly Property LogDir As String
        Get
            Return Path.Combine(GetDLLPath, "Logs")
        End Get
    End Property

    ''' <summary>
    ''' Thread-safe logging. Never throws: logging must not be able to crash the game.
    ''' </summary>
    Public Sub WriteLog(msg As String)
        Try
            SyncLock _logLock
                Directory.CreateDirectory(LogDir)
                File.AppendAllText(Path.Combine(LogDir, $"{Now:yyyy-MM-dd}.log"), $"{Now:hh:mm:ss tt} - {msg}{vbCrLf}")
            End SyncLock
        Catch
        End Try
    End Sub

    Public Function GetDLLPath() As String
        GetDLLPath = New FileInfo(New Uri(Reflection.Assembly.GetExecutingAssembly().CodeBase).LocalPath).DirectoryName
    End Function

    Public Function FormatFileSize(ByVal FileSizeBytes As Long) As String
        Dim sizeTypes() As String = {"b", "Kb", "Mb", "Gb"}
        Dim Len As Decimal = FileSizeBytes
        Dim sizeType As Integer = 0
        Do While Len > 1024
            Len = Decimal.Round(Len / 1024, 2)
            sizeType += 1
            If sizeType >= sizeTypes.Length - 1 Then Exit Do
        Loop

        Dim Resp As String = Len.ToString("N2", CultureInfo.CurrentCulture) & " " & sizeTypes(sizeType)
        Return Resp
    End Function

    Public Sub OpenMissionNotes(rowid As Integer)
        Dim fn As String = Path.Combine(AppPath, "MissionNotes" & rowid & ".txt")
        Dim txt As String = GetUserNotesFromDb(rowid)
        File.WriteAllText(fn, txt)
        Process.Start(fn)
    End Sub

    Public Sub ImportMissionNotes()
        For Each fi As FileInfo In New DirectoryInfo(AppPath).GetFiles("MissionNotes*.txt", SearchOption.TopDirectoryOnly)
            Dim txt As String = File.ReadAllText(fi.FullName)
            Dim rowid As Integer = CInt(fi.Name.Replace("MissionNotes", "").Replace(".txt", ""))
            fi.Delete()
            SaveUserNote(rowid, txt)
        Next
    End Sub

    ''' <summary>
    ''' Compresses supplied string into a GZipped byte array.
    ''' </summary>
    ''' <param name="value"></param>
    ''' <returns></returns>
    <Extension()>
    Function Compress(value As String) As Byte()
        Using mso As New MemoryStream
            Using gz As New GZipStream(mso, CompressionMode.Compress)
                Using sw As New StreamWriter(gz)
                    sw.Write(value)
                End Using
            End Using
            Compress = mso.ToArray
        End Using
    End Function

    ''' <summary>
    ''' Expands GZipped byte array into a string.
    ''' </summary>
    ''' <param name="value"></param>
    ''' <returns></returns>
    <Extension()>
    Function Expand(value As Byte()) As String
        Using msi As New MemoryStream(value)
            Using gz As New GZipStream(msi, CompressionMode.Decompress)
                Using sr As New StreamReader(gz)
                    Expand = sr.ReadToEnd
                End Using
            End Using
        End Using
    End Function

    ''' <summary>
    ''' Prepares a string to be used in an SQL command.
    ''' </summary>
    ''' <param name="value"></param>
    ''' <returns></returns>
    <Extension()>
    Function SQLify(value As String) As String
        value = value & vbNullString
        value = value.Trim
        value = value.Replace("'", "''")
        Return value
    End Function

    ''' <summary>
    ''' Escapes a search term for a DataView RowFilter LIKE clause: quotes are doubled and the
    ''' wildcard/bracket characters * % [ ] are wrapped in brackets so they match literally.
    ''' </summary>
    <Extension()>
    Function EscapeLike(value As String) As String
        Dim sb As New System.Text.StringBuilder
        For Each c As Char In If(value, "")
            Select Case c
                Case "["c, "]"c, "*"c, "%"c : sb.Append("["c).Append(c).Append("]"c)
                Case "'"c : sb.Append("''")
                Case Else : sb.Append(c)
            End Select
        Next
        Return sb.ToString
    End Function

    <Extension()>
    Function bak(Filename As String) As String
        Return Filename & ".bak"
    End Function

    <Extension()>
    Function tfmm(Filename As String) As String
        Return Filename & ".tfmm"
    End Function
    ''' <summary>File name of the setup guide shipped next to TFMM.dll.</summary>
    Public Const SetupGuideFile As String = "TFMM Setup Guide.html"

    ''' <summary>Opens the setup guide in the default browser (Help > Setup Guide, Settings > Setup Guide).</summary>
    Public Sub OpenSetupGuide()
        Dim guide As String = Path.Combine(AppPath, SetupGuideFile)
        WriteLog("OpenSetupGuide: " & guide)
        If Not File.Exists(guide) Then
            MsgBox("The setup guide wasn't found:" & vbCrLf & guide, MsgBoxStyle.Exclamation)
            Exit Sub
        End If
        Try
            Process.Start(New ProcessStartInfo(guide) With {.UseShellExecute = True})
        Catch ex As Exception
            WriteLog("OpenSetupGuide failed: " & ex.ToString)
            MsgBox("Could not open the setup guide:" & vbCrLf & ex.Message, MsgBoxStyle.Exclamation)
        End Try
    End Sub
End Module
