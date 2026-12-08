Imports System.Data
Imports System.Diagnostics
Imports System.IO
Imports map = BoycoT.TFMM.MissionArchiveParser

Module fmselSync

    Public Event SyncInfo(sender As Object, e As EventArgs)

    ' Archives opened by the running Sync / Rescan / Re-read, and how long it has been running.
    Private _archivesOpened As Integer
    Private ReadOnly _sw As New Stopwatch

    ''' <summary>Time since the running Sync / Rescan / Re-read started (shown next to the progress bar).</summary>
    Public ReadOnly Property SyncElapsed As TimeSpan
        Get
            Return _sw.Elapsed
        End Get
    End Property

    Private Function LogTiming(what As String) As String
        _sw.Stop()
        Dim msg As String = $"{what} finished in {_sw.Elapsed:h\:mm\:ss}, {_archivesOpened} archive(s) opened" &
                            If(_archivesOpened > 0, $", {_sw.Elapsed.TotalSeconds / _archivesOpened:0.00} s each", "")
        WriteLog(msg)
        Return msg
    End Function

    Public Async Sub SyncMissionFolders()
        Dim result As New SyncInfoEventArgs With {.IsComplete = True}
        _archivesOpened = 0
        _sw.Restart()
        Try
            Await Task.Run(Sub() SyncMissionFoldersCore(result))
        Catch ex As Exception
            WriteLog("SyncMissionFolders failed: " & ex.ToString)
        Finally
            result.Summary = LogTiming("Sync")
            ' Always tell the UI we're done, even after an error, so it can restore
            ' the Sync button and re-attach the RowChanged (save) handler.
            RaiseEvent SyncInfo(Nothing, result)
        End Try
    End Sub

    Private Sub SyncMissionFoldersCore(result As SyncInfoEventArgs)
        Dim cmp As StringComparer = StringComparer.OrdinalIgnoreCase
        Dim KnownPaths As New HashSet(Of String)(cmp)            'full path of every archive in the DB
        Dim RowIdByHash As New Dictionary(Of String, Integer)(cmp)
        Dim MissingRowIds As New HashSet(Of Integer)             'archive gone, but its folder is reachable
        Dim DirReachable As New Dictionary(Of String, Boolean)(cmp)

        For Each dr As DataRow In GetMissionLocationsFromDb().Rows
            Dim rowid As Integer = CInt(dr("rowid"))
            Dim dir As String = dr("Directory").ToString.Trim
            Dim fullPath As String = Path.Combine(dir, dr("Filename").ToString.Trim)
            KnownPaths.Add(fullPath)
            Dim hash As String = dr("Hash").ToString.Trim
            If hash <> "" AndAlso Not RowIdByHash.ContainsKey(hash) Then RowIdByHash.Add(hash, rowid)
            ' Only treat a mission as deleted when we can actually see its folder. An offline
            ' drive or disconnected share must never wipe ratings and notes.
            Dim reachable As Boolean
            If Not DirReachable.TryGetValue(dir, reachable) Then
                reachable = Directory.Exists(dir)       'checked once per folder: offline shares can be slow
                DirReachable(dir) = reachable
            End If
            If reachable AndAlso Not File.Exists(fullPath) Then MissingRowIds.Add(rowid)
        Next

        Dim FMArchives As New List(Of FileInfo)
        For Each fmdir As String In lstFMDirs.ToList
            If Directory.Exists(fmdir) Then
                FMArchives.AddRange(New DirectoryInfo(fmdir).GetFilesByExtensions(".zip", ".7z", ".rar"))
            Else
                WriteLog("Sync: FM folder not found, skipped: " & fmdir)
            End If
        Next

        For i As Integer = 0 To FMArchives.Count - 1
            Dim archive As FileInfo = FMArchives(i)
            RaiseEvent SyncInfo(Nothing, New SyncInfoEventArgs With {.FileCount = FMArchives.Count, .Filename = archive.Name, .Index = i})
            If KnownPaths.Contains(archive.FullName) Then Continue For

            Try
                Dim md5 As String = CStr(map.GetMD5(archive.FullName))
                Dim existingId As Integer
                If RowIdByHash.TryGetValue(md5, existingId) Then
                    If MissingRowIds.Remove(existingId) Then
                        ' Same archive, new name or folder: keep its rating, status and notes.
                        UpdateMissionLocation(existingId, archive)
                        result.MovedFiles(existingId) = archive
                        WriteLog("Sync: mission moved, row " & existingId & " -> " & archive.FullName)
                    Else
                        WriteLog("Sync: duplicate archive skipped: " & archive.FullName)
                    End If
                    Continue For
                End If

                Dim mi As map.MissionInfo = ParseCounted(archive.FullName)
                If mi.ArchiveFile Is Nothing Then
                    WriteLog("Sync: could not parse " & archive.FullName & ": " & mi.ErrorMessage)
                Else
                    InsertNewMissionFile(mi)
                    RowIdByHash(mi.MD5) = mi.rowid
                    KnownPaths.Add(archive.FullName)
                    RaiseEvent SyncInfo(Nothing, New SyncInfoEventArgs With {.FileCount = FMArchives.Count, .Filename = archive.Name, .Index = i, .mi = mi})
                End If
            Catch ex As Exception
                ' One bad archive must not abort the whole sync (or crash the game).
                WriteLog("Sync: error processing " & archive.FullName & ": " & ex.ToString)
            End Try
        Next

        For Each rowid As Integer In MissingRowIds
            Try
                RemoveMissionFromDb(rowid)
                result.RemovedRowIds.Add(rowid)
                WriteLog("Sync: archive no longer exists, removed row " & rowid)
            Catch ex As Exception
                WriteLog("Sync: could not remove row " & rowid & ": " & ex.Message)
            End Try
        Next
    End Sub

    ''' <summary>
    ''' Reads the .mis files of every mission that has no NewDark/Scripts info yet (synced by an older
    ''' version). Ver is left alone, since the user may have corrected it; disagreements are logged.
    ''' Raises the same SyncInfo progress/completion events as a sync.
    ''' </summary>
    Public Async Sub RescanMissionDetails(Optional all As Boolean = False)
        Dim result As New SyncInfoEventArgs With {.IsComplete = True}
        _archivesOpened = 0
        _sw.Restart()
        Try
            Await Task.Run(Sub() RescanMissionDetailsCore(result, all))
        Catch ex As Exception
            WriteLog("RescanMissionDetails failed: " & ex.ToString)
        Finally
            result.Summary = LogTiming("Rescan Mission Details")
            result.ShowSummary = True
            RaiseEvent SyncInfo(Nothing, result)
        End Try
    End Sub

    Private Sub RescanMissionDetailsCore(result As SyncInfoEventArgs, all As Boolean)
        Dim rows As DataTable = GetMissionsWithoutDetailsFromDb(all)
        WriteLog("Rescan: " & rows.Rows.Count & If(all, " missions (all)", " missions without details"))
        For i As Integer = 0 To rows.Rows.Count - 1
            Dim dr As DataRow = rows.Rows(i)
            Dim rowid As Integer = CInt(dr("rowid"))
            Dim archive As String = Path.Combine(dr("Directory").ToString.Trim, dr("Filename").ToString.Trim)
            RaiseEvent SyncInfo(Nothing, New SyncInfoEventArgs With {.FileCount = rows.Rows.Count, .Filename = dr("Filename").ToString, .Index = i})
            If Not File.Exists(archive) Then Continue For   'offline share or deleted: try again next time

            Try
                Dim d As map.MissionDetails = ScanCounted(archive)
                If d.ErrorMessage IsNot Nothing Then
                    WriteLog("Rescan: could not read " & archive & ": " & d.ErrorMessage)
                    Continue For
                End If
                UpdateMissionDetails(rowid, d.NewDark, d.Scripts)
                result.Details(rowid) = d
                Dim storedVer As String = dr("Ver").ToString
                If d.Game <> map.Game.Unk AndAlso d.Game.ToString <> storedVer Then
                    WriteLog($"Rescan: {archive} is listed as {storedVer}, but its .mis files say {d.Game}. Double-click its Ver cell to change it if the list is wrong.")
                End If
            Catch ex As Exception
                WriteLog("Rescan: error processing " & archive & ": " & ex.ToString)
            End Try
        Next
    End Sub

    ''' <summary>
    ''' Older versions read readmes as ASCII, so accented letters were stored as "?" (e.g. "Kr?lestwo"),
    ''' and DOS-code-page readmes could come out as "K”rperfresser". Finds missions whose name, author or
    ''' stored readme text shows such damage inside a word (see MangledText), re-reads their archives, and
    ''' replaces the readme texts. Name/author are only replaced while they still look damaged, so
    ''' hand-edited ones are kept.
    ''' Raises the same SyncInfo progress/completion events as a sync.
    ''' </summary>
    Public Async Sub RereadMissionText()
        Dim result As New SyncInfoEventArgs With {.IsComplete = True}
        _archivesOpened = 0
        _sw.Restart()
        Try
            Await Task.Run(Sub() RereadMissionTextCore(result))
        Catch ex As Exception
            WriteLog("RereadMissionText failed: " & ex.ToString)
        Finally
            result.Summary = LogTiming("Re-read Mission Text")
            result.ShowSummary = True
            RaiseEvent SyncInfo(Nothing, result)
        End Try
    End Sub

    ' Text damaged by older decoding, inside a word:
    '  - "?" (read as ASCII), e.g. "Kr?lestwo"
    '  - a DOS-code-page letter read as Windows text: C1 control chars (ü -> U+0081 is invisible) or
    '    Windows punctuation such as „ ” ‚ (ä ö é), e.g. "K”rperfresser", "N„chte"
    Private ReadOnly MangledText As New System.Text.RegularExpressions.Regex(
        "[A-Za-z0-9]\?[A-Za-z]|[A-Za-z][\u0080-\u009F\u201A\u201E\u2026\u2020\u2021\u02C6\u2030\u2039\u2018\u201C\u201D\u2022\u2013\u2014\u02DC\u2122\u203A][A-Za-z]")

    Private Sub RereadMissionTextCore(result As SyncInfoEventArgs)
        ' Find the missions that need it (stored readmes are decompressed locally; no archive access yet).
        Dim todo As New List(Of Tuple(Of DataRow, Boolean, Boolean))
        For Each dr As DataRow In GetMissionTextFromDb().Rows
            Dim nameBad As Boolean = MangledText.IsMatch(dr("MissionName").ToString)
            Dim authorBad As Boolean = MangledText.IsMatch(dr("Author").ToString)
            Dim textBad As Boolean = False
            If Not (nameBad OrElse authorBad) Then
                Dim nv As Collections.Specialized.NameValueCollection = SelectInfoFiles(CInt(dr("rowid")))
                For Each key As String In nv
                    If MangledText.IsMatch(nv(key)) Then
                        textBad = True
                        Exit For
                    End If
                Next
            End If
            If nameBad OrElse authorBad OrElse textBad Then todo.Add(Tuple.Create(dr, nameBad, authorBad))
        Next
        WriteLog("Re-read text: " & todo.Count & " missions have '?' in place of accented letters")

        For i As Integer = 0 To todo.Count - 1
            Dim dr As DataRow = todo(i).Item1
            Dim rowid As Integer = CInt(dr("rowid"))
            Dim archive As String = Path.Combine(dr("Directory").ToString.Trim, dr("Filename").ToString.Trim)
            RaiseEvent SyncInfo(Nothing, New SyncInfoEventArgs With {.FileCount = todo.Count, .Filename = dr("Filename").ToString, .Index = i})
            If Not File.Exists(archive) Then Continue For

            Try
                Dim mi As map.MissionInfo = ParseCounted(archive)
                If mi.ArchiveFile Is Nothing Then
                    WriteLog("Re-read text: could not read " & archive & ": " & mi.ErrorMessage)
                    Continue For
                End If
                Dim newName As String = If(todo(i).Item2 AndAlso Not String.IsNullOrWhiteSpace(mi.Title) AndAlso mi.Title <> dr("MissionName").ToString, mi.Title, Nothing)
                Dim newAuthor As String = If(todo(i).Item3 AndAlso Not String.IsNullOrWhiteSpace(mi.Author) AndAlso mi.Author <> dr("Author").ToString, mi.Author, Nothing)
                ReplaceMissionText(rowid, If(mi.InfoFiles, New List(Of map.InfoFile)), newName, newAuthor)
                If newName IsNot Nothing OrElse newAuthor IsNot Nothing Then
                    result.TextUpdates(rowid) = {newName, newAuthor}
                    WriteLog($"Re-read text: {archive}: " & If(newName IsNot Nothing, $"name ""{dr("MissionName")}"" -> ""{newName}"" ", "") & If(newAuthor IsNot Nothing, $"author ""{dr("Author")}"" -> ""{newAuthor}""", ""))
                End If
            Catch ex As Exception
                WriteLog("Re-read text: error processing " & archive & ": " & ex.ToString)
            End Try
        Next
    End Sub

    Public Async Function ParseMissionFile(filename As String) As Task(Of map.MissionInfo)
        Debug.WriteLine("ParseMissionFile: " & filename)
        Dim FileHashList As DataTable = Await Task.Run(Function() GetFileHashListFromDb()).ConfigureAwait(False)

        Dim HashList As New List(Of String)

        For Each dr As DataRow In FileHashList.Rows
            HashList.Add(dr("Hash").ToString.Trim)
        Next
        HashList.Sort()

        Dim mi As map.MissionInfo = Await Task.Run(Function() map.ParseMissionArchive(filename))

        If mi.ArchiveFile Is Nothing Then
            WriteLog("ParseMissionFile: could not parse " & filename & ": " & mi.ErrorMessage)
            mi.Title = "Could not read " & Path.GetFileName(filename) & ". See the Logs folder for details."
        ElseIf HashList.Contains(mi.MD5) Then
            Dim ExistingFileName = FileHashList.AsEnumerable.Where(Function(row) row("Hash").ToString = mi.MD5).Select(Function(row) row("Filename"))(0)
            mi.Title = $"Mission already exists as {ExistingFileName}"
        Else
            Await Task.Run(Sub() InsertNewMissionFile(mi))
        End If

        Return mi
    End Function

    Private Function ParseCounted(archive As String) As map.MissionInfo
        Threading.Interlocked.Increment(_archivesOpened)
        Return map.ParseMissionArchive(archive)
    End Function

    Private Function ScanCounted(archive As String) As map.MissionDetails
        Threading.Interlocked.Increment(_archivesOpened)
        Return map.ScanMissionDetails(archive)
    End Function

    <System.Runtime.CompilerServices.Extension>
    Public Function GetFilesByExtensions(dir As DirectoryInfo, ParamArray extensions As String()) As IEnumerable(Of FileInfo)
        If extensions Is Nothing Then
            Throw New ArgumentNullException("extensions")
        End If
        Dim files As IEnumerable(Of FileInfo) = dir.EnumerateFiles()
        Return files.Where(Function(f) extensions.Contains(f.Extension, StringComparer.OrdinalIgnoreCase))
    End Function

End Module
