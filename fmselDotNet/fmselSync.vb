Imports System.Data
Imports System.IO
Imports map = BoycoT.TFMM.MissionArchiveParser

Module fmselSync

    Public Event SyncInfo(sender As Object, e As EventArgs)

    Public Async Sub SyncMissionFolders()
        Dim result As New SyncInfoEventArgs With {.IsComplete = True}
        Try
            Await Task.Run(Sub() SyncMissionFoldersCore(result))
        Catch ex As Exception
            WriteLog("SyncMissionFolders failed: " & ex.ToString)
        Finally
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

                Dim mi As map.MissionInfo = map.ParseMissionArchive(archive.FullName)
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
    Public Async Sub RescanMissionDetails()
        Dim result As New SyncInfoEventArgs With {.IsComplete = True}
        Try
            Await Task.Run(Sub() RescanMissionDetailsCore(result))
        Catch ex As Exception
            WriteLog("RescanMissionDetails failed: " & ex.ToString)
        Finally
            RaiseEvent SyncInfo(Nothing, result)
        End Try
    End Sub

    Private Sub RescanMissionDetailsCore(result As SyncInfoEventArgs)
        Dim rows As DataTable = GetMissionsWithoutDetailsFromDb()
        WriteLog("Rescan: " & rows.Rows.Count & " missions without details")
        For i As Integer = 0 To rows.Rows.Count - 1
            Dim dr As DataRow = rows.Rows(i)
            Dim rowid As Integer = CInt(dr("rowid"))
            Dim archive As String = Path.Combine(dr("Directory").ToString.Trim, dr("Filename").ToString.Trim)
            RaiseEvent SyncInfo(Nothing, New SyncInfoEventArgs With {.FileCount = rows.Rows.Count, .Filename = dr("Filename").ToString, .Index = i})
            If Not File.Exists(archive) Then Continue For   'offline share or deleted: try again next time

            Try
                Dim d As map.MissionDetails = map.ScanMissionDetails(archive)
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

        'Await Task.Run(Sub()
        '                   Dim FileHashList As DataTable = GetFileHashListFromDb()
        '                   Dim HashList As New List(Of String)

        '                   For Each dr As DataRow In FileHashList.Rows
        '                       HashList.Add(dr("Hash").ToString.Trim)
        '                   Next
        '                   HashList.Sort()

        '                   Dim mi As map.MissionInfo = map.ParseMissionArchive(filename)

        '                   If Not HashList.Contains(mi.MD5) Then
        '                       InsertNewMissionFile(mi)
        '                   End If
        '               End Sub)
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
