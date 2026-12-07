Imports System.IO
Imports System.Data.SQLite
Imports map = BoycoT.TFMM.MissionArchiveParser
Imports System.Collections.Specialized

Module SQLite

    Public dtMissions As DataTable
    Public dvMissions As DataView

    Private ReadOnly dbFile As String = Path.Combine(AppPath, "TFMM.db")
    Private ReadOnly ConnStr As String = New SQLiteConnectionStringBuilder With {.DataSource = dbFile, .Version = 3}.ConnectionString

    Public Sub InitializeDb()
        Using Conn As New SqliteConnection(ConnStr)
            Conn.Open()
            Using Cmd As New SqliteCommand
                Cmd.Connection = Conn
                Cmd.CommandText = My.Settings.CreateTableFMFiles
                Cmd.ExecuteNonQuery()
                Cmd.CommandText = My.Settings.CreateTableInfoFiles
                Cmd.ExecuteNonQuery()
                Cmd.CommandText = My.Settings.CreateTriggerFMDelete
                Cmd.ExecuteNonQuery()
                Cmd.CommandText = My.Settings.CreateTableUserNotes
                Cmd.ExecuteNonQuery()
            End Using
            AddColumnIfMissing(Conn, "FMFiles", "NewDark", "INT")      'NULL = not scanned yet
            AddColumnIfMissing(Conn, "FMFiles", "Scripts", "TEXT")
        End Using
        dtMissions = GetAllMissionsFromDb()
        dvMissions = New DataView(dtMissions)
        If Not ViewAllMissions Then dvMissions.RowFilter = "Ver = '" & GameVersion & "'"
    End Sub

    ''' <summary>
    ''' Upgrades databases created by older versions in place.
    ''' </summary>
    Private Sub AddColumnIfMissing(conn As SQLiteConnection, table As String, column As String, type As String)
        Using cmd As New SQLiteCommand($"PRAGMA table_info({table})", conn)
            Using r As SQLiteDataReader = cmd.ExecuteReader
                While r.Read
                    If String.Equals(r("name").ToString, column, StringComparison.OrdinalIgnoreCase) Then Exit Sub
                End While
            End Using
        End Using
        Using cmd As New SQLiteCommand($"ALTER TABLE {table} ADD COLUMN {column} {type}", conn)
            cmd.ExecuteNonQuery()
        End Using
    End Sub

    Private Function CreateDbCommand(cmdText As String) As SQLiteCommand
        CreateDbCommand = New SQLiteCommand(cmdText, CreateDbConnection)
    End Function

    Private Function CreateDbConnection() As SQLiteConnection
        Return New SQLiteConnection(ConnStr)
    End Function

    Public Function dbExecuteNonQuery(cmdText As String) As Integer
        With CreateDbCommand(cmdText)
            .Connection.Open()
            dbExecuteNonQuery = .ExecuteNonQuery
            .Connection.Close()
        End With
    End Function

    Public Function dbExecuteQuery(cmdText As String) As DataTable
        dbExecuteQuery = New DataTable
        With CreateDbCommand(cmdText)
            .Connection.Open()
            dbExecuteQuery.Load(.ExecuteReader)
            .Connection.Close()
        End With
    End Function

    Public Function GetAllMissionsFromDb() As DataTable
        ' Column order must match the cols enum (NewDark/Scripts were added after the original 13).
        GetAllMissionsFromDb = dbExecuteQuery("SELECT rowid, Ver, Filename, FileSize, MissionName, Author, ReleaseDate, Rating, Completed, FileTypes, Directory, InstallFolder, Hash, NewDark, Scripts FROM FMFiles")
    End Function

    Public Function GetUserNotesFromDb(rowid As Integer) As String
        With CreateDbCommand(String.Format(My.Settings.SelectUserNotes, rowid))
            .Connection.Open()
            GetUserNotesFromDb = .ExecuteScalar
            .Connection.Close()
        End With
    End Function

    Public Sub SaveUserNote(rowid As Integer, Note As String)
        dbExecuteNonQuery(String.Format(My.Settings.UpdateUserNote, rowid, Note.SQLify))
    End Sub

    Public Sub InsertNewMissionFile(ByRef mi As map.MissionInfo)
        Dim rslt As Integer = 0
        Using conn As New SQLiteConnection(ConnStr)
            conn.Open()
            Using cmd As New SQLiteCommand(My.Settings.InsertMissionFile, conn)
                cmd.Parameters.Add("@Ver", DbType.String, 255).Value = mi.Game.ToString
                cmd.Parameters.Add("@Filename", DbType.String, 255).Value = mi.ArchiveFile.Name
                cmd.Parameters.Add("@FileSize", DbType.Int32).Value = mi.ArchiveFile.Length
                cmd.Parameters.Add("@MissionName", DbType.String, 255).Value = mi.Title
                cmd.Parameters.Add("@Author", DbType.String, 255).Value = mi.Author
                cmd.Parameters.Add("@ReleaseDate", DbType.Date).Value = mi.ReleaseDate.ToString("yyyy-MM-dd")
                cmd.Parameters.Add("@Rating", DbType.Int32).Value = 0
                cmd.Parameters.Add("@Completed", DbType.String, 255).Value = "No"
                cmd.Parameters.Add("@FileTypes", DbType.String, 255).Value = mi.FileTypes
                cmd.Parameters.Add("@Directory", DbType.String, 255).Value = mi.ArchiveFile.DirectoryName
                cmd.Parameters.Add("@InstallFolder", DbType.String, 255).Value = mi.InstallDirName
                cmd.Parameters.Add("@Hash", DbType.String, 255).Value = mi.MD5
                If cmd.ExecuteNonQuery > 0 Then
                    cmd.CommandText = "SELECT last_insert_rowid()"
                    mi.rowid = cmd.ExecuteScalar
                    cmd.CommandText = My.Settings.InsertInfoFile
                    For Each f As map.InfoFile In mi.InfoFiles
                        Dim bytes As Byte() = f.FileContent.Compress
                        cmd.Parameters.Clear()
                        cmd.Parameters.Add("@FMFilesId", DbType.Int32).Value = mi.rowid
                        cmd.Parameters.Add("@Filename", DbType.String, 255).Value = f.Filename
                        cmd.Parameters.Add("@Content", DbType.Binary, bytes.Length).Value = bytes
                        cmd.ExecuteNonQuery()
                    Next
                    UpdateMissionDetails(conn, mi.rowid, mi.NewDark, mi.Scripts)
                End If
            End Using
        End Using
    End Sub

    Public Function SelectInfoFiles(fmId As Integer) As NameValueCollection
        Dim nv As New NameValueCollection
        With CreateDbCommand(String.Format(My.Settings.SelectInfoFiles, fmId))
            .Connection.Open()
            Dim reader As SQLiteDataReader = .ExecuteReader
            While reader.Read
                Dim Filename As String = reader.Item(0).ToString
                Dim Data As String = CType(reader.Item(1), Byte()).Expand
                nv.Add(Filename, Data)
            End While
            .Connection.Close()
        End With
        Return nv
    End Function

    Public Sub DeleteMissionFile(folderName As String, filename As String)
        dbExecuteNonQuery(String.Format(My.Settings.DeleteMissionFile, folderName, filename))
    End Sub

    Public Sub UpdateMissionFile(rowid As Integer, MissionName As String, Author As String, ReleaseDate As String, Rating As Integer, Completed As String)
        dbExecuteNonQuery(String.Format(My.Settings.UpdateFMFiles, MissionName, Author, ReleaseDate, Rating, Completed, rowid))
    End Sub

    Public Function GetFileHashListFromDb() As DataTable
        GetFileHashListFromDb = dbExecuteQuery(My.Settings.SelectFileHash)
    End Function

    Public Sub dtMissions_RowChanged(sender As Object, e As DataRowChangeEventArgs) 'Handles dtMissions.RowChanged
        ' Only user edits need saving. Rows added from a sync/parse are already in the DB,
        ' and AcceptChanges raises a Commit event that needs nothing.
        If e.Action <> DataRowAction.Change Then Exit Sub
        'UPDATE FMFiles SET Ver = '{0}', MissionName = '{1}', Author = '{2}', ReleaseDate = '{3}', Rating = {4}, Completed = '{5}' WHERE rowid = {6}
        Dim released As Object = e.Row.Item(cols.Released)
        Dim releasedText As String = If(released IsNot Nothing AndAlso Not IsDBNull(released) AndAlso IsDate(released), CDate(released).ToString("yyyy-MM-dd"), "")
        Dim rating As Integer = 0
        If Not IsDBNull(e.Row.Item(cols.Rating)) Then Integer.TryParse(e.Row.Item(cols.Rating).ToString, rating)
        Dim cmd As String = String.Format(My.Settings.UpdateFMFiles, e.Row.Item(cols.Ver).ToString.SQLify, e.Row.Item(cols.MissionName).ToString.SQLify, e.Row.Item(cols.Author).ToString.SQLify, releasedText, rating, e.Row.Item(cols.Completed).ToString.SQLify, e.Row.Item(cols.id))
        With CreateDbCommand(cmd)
            .Connection.Open()
            .ExecuteNonQuery()
            .Connection.Close()
        End With
    End Sub

    ''' <summary>
    ''' rowid, Filename, Directory, MissionName, Author for every mission.
    ''' </summary>
    Public Function GetMissionTextFromDb() As DataTable
        Return dbExecuteQuery("SELECT rowid, Filename, Directory, MissionName, Author FROM FMFiles")
    End Function

    ''' <summary>
    ''' Replaces a mission's stored readme texts and, when given (not Nothing), its name/author.
    ''' </summary>
    Public Sub ReplaceMissionText(rowid As Integer, infoFiles As List(Of map.InfoFile), newName As String, newAuthor As String)
        Using conn As New SQLiteConnection(ConnStr)
            conn.Open()
            Using tx As SQLiteTransaction = conn.BeginTransaction
                Using cmd As New SQLiteCommand("DELETE FROM InfoFiles WHERE FMFilesId = @rowid", conn, tx)
                    cmd.Parameters.AddWithValue("@rowid", rowid)
                    cmd.ExecuteNonQuery()
                End Using
                For Each f As map.InfoFile In infoFiles
                    Dim bytes As Byte() = f.FileContent.Compress
                    Using cmd As New SQLiteCommand(My.Settings.InsertInfoFile, conn, tx)
                        cmd.Parameters.Add("@FMFilesId", DbType.Int32).Value = rowid
                        cmd.Parameters.Add("@Filename", DbType.String, 255).Value = f.Filename
                        cmd.Parameters.Add("@Content", DbType.Binary, bytes.Length).Value = bytes
                        cmd.ExecuteNonQuery()
                    End Using
                Next
                If newName IsNot Nothing Then
                    Using cmd As New SQLiteCommand("UPDATE FMFiles SET MissionName = @v WHERE rowid = @rowid", conn, tx)
                        cmd.Parameters.AddWithValue("@v", newName)
                        cmd.Parameters.AddWithValue("@rowid", rowid)
                        cmd.ExecuteNonQuery()
                    End Using
                End If
                If newAuthor IsNot Nothing Then
                    Using cmd As New SQLiteCommand("UPDATE FMFiles SET Author = @v WHERE rowid = @rowid", conn, tx)
                        cmd.Parameters.AddWithValue("@v", newAuthor)
                        cmd.Parameters.AddWithValue("@rowid", rowid)
                        cmd.ExecuteNonQuery()
                    End Using
                End If
                tx.Commit()
            End Using
        End Using
    End Sub

    Public Sub UpdateMissionDetails(rowid As Integer, newDark As Boolean, scripts As String)
        Using conn As New SQLiteConnection(ConnStr)
            conn.Open()
            UpdateMissionDetails(conn, rowid, newDark, scripts)
        End Using
    End Sub

    Private Sub UpdateMissionDetails(conn As SQLiteConnection, rowid As Integer, newDark As Boolean, scripts As String)
        Using cmd As New SQLiteCommand("UPDATE FMFiles SET NewDark = @NewDark, Scripts = @Scripts WHERE rowid = @rowid", conn)
            cmd.Parameters.AddWithValue("@NewDark", If(newDark, 1, 0))
            cmd.Parameters.AddWithValue("@Scripts", If(scripts, ""))
            cmd.Parameters.AddWithValue("@rowid", rowid)
            cmd.ExecuteNonQuery()
        End Using
    End Sub

    ''' <summary>
    ''' Missions synced before TFMM read NewDark/Scripts from the .mis files.
    ''' </summary>
    Public Function GetMissionsWithoutDetailsFromDb() As DataTable
        Return dbExecuteQuery("SELECT rowid, Filename, Directory, Ver FROM FMFiles WHERE NewDark IS NULL")
    End Function

    ''' <summary>
    ''' rowid, Filename, Directory, Hash for every mission in the DB.
    ''' </summary>
    Public Function GetMissionLocationsFromDb() As DataTable
        Return dbExecuteQuery("SELECT rowid, Filename, Directory, Hash FROM FMFiles")
    End Function

    ''' <summary>
    ''' Points an existing mission row at a moved/renamed archive (keeps rating, status and notes).
    ''' </summary>
    Public Sub UpdateMissionLocation(rowid As Integer, fi As FileInfo)
        Using conn As New SQLiteConnection(ConnStr)
            conn.Open()
            Using cmd As New SQLiteCommand("UPDATE FMFiles SET Filename = @Filename, Directory = @Directory, FileSize = @FileSize WHERE rowid = @rowid", conn)
                cmd.Parameters.AddWithValue("@Filename", fi.Name)
                cmd.Parameters.AddWithValue("@Directory", fi.DirectoryName)
                cmd.Parameters.AddWithValue("@FileSize", fi.Length)
                cmd.Parameters.AddWithValue("@rowid", rowid)
                cmd.ExecuteNonQuery()
            End Using
        End Using
    End Sub

    ''' <summary>
    ''' Removes a mission and its notes (the FMDelete trigger removes its info files).
    ''' Notes must go too: SQLite can reuse the rowid for the next new mission.
    ''' </summary>
    Public Sub RemoveMissionFromDb(rowid As Integer)
        Using conn As New SQLiteConnection(ConnStr)
            conn.Open()
            Using tx As SQLiteTransaction = conn.BeginTransaction
                Using cmd As New SQLiteCommand("DELETE FROM FMFiles WHERE rowid = @rowid", conn, tx)
                    cmd.Parameters.AddWithValue("@rowid", rowid)
                    cmd.ExecuteNonQuery()
                    cmd.CommandText = "DELETE FROM UserNotes WHERE FMFilesId = @rowid"
                    cmd.ExecuteNonQuery()
                End Using
                tx.Commit()
            End Using
        End Using
    End Sub

    Public ReadOnly Property TotalRowCount As Integer
        Get
            Return dtMissions.Rows.Count
        End Get
    End Property

    Public ReadOnly Property FilteredRowCount As Integer
        Get
            Return dvMissions.Count
        End Get
    End Property

End Module
