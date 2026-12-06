Imports System.Data
Imports System.IO
Imports map = BoycoT.TFMM.MissionArchiveParser

Module fmselSync

    Public Event SyncInfo(sender As Object, e As EventArgs)

    Public Async Sub SyncMissionFolders()
        Try
            Await Task.Run(AddressOf SyncMissionFoldersCore)
        Catch ex As Exception
            WriteLog("SyncMissionFolders failed: " & ex.ToString)
        Finally
            ' Always tell the UI we're done, even after an error, so it can restore
            ' the Sync button and re-attach the RowChanged (save) handler.
            RaiseEvent SyncInfo(Nothing, New SyncInfoEventArgs With {.IsComplete = True})
        End Try
    End Sub

    Private Sub SyncMissionFoldersCore()
        Dim FileHashList As DataTable = GetFileHashListFromDb()
        Dim FileList As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim HashList As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim FMArchives As New List(Of FileInfo)

        For Each dr As DataRow In FileHashList.Rows
            FileList.Add(dr("Filename").ToString.Trim)
            HashList.Add(dr("Hash").ToString.Trim)
        Next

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
            If FileList.Contains(archive.Name) Then Continue For

            Try
                Dim mi As map.MissionInfo = map.ParseMissionArchive(archive.FullName)
                If mi.ArchiveFile Is Nothing Then
                    ' Parser failed and returned an empty MissionInfo.
                    WriteLog("Sync: could not parse " & archive.FullName)
                ElseIf Not HashList.Contains(mi.MD5) Then
                    InsertNewMissionFile(mi)
                    HashList.Add(mi.MD5)
                    FileList.Add(archive.Name)
                    RaiseEvent SyncInfo(Nothing, New SyncInfoEventArgs With {.FileCount = FMArchives.Count, .Filename = archive.Name, .Index = i, .mi = mi})
                End If
            Catch ex As Exception
                ' One bad archive must not abort the whole sync (or crash the game).
                WriteLog("Sync: error processing " & archive.FullName & ": " & ex.ToString)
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

        If HashList.Contains(mi.MD5) Then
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
