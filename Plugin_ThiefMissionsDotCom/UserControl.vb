Imports System.Drawing
Imports System.Net
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Windows.Forms
Imports System.IO
Imports System.Linq

Public Class UserControl

    Private dt As DataTable
    Private dv As DataView
    Private WithEvents chkHideExistingMissions As New CheckBox With {.Text = "Hide Existing Missions", .BackColor = Color.Transparent}
    Private Const BaseUrl As String = "https://thiefmissions.com"

    ' Game= values on thiefmissions.com that TFMM can play (Dark Mod is not a Dark Engine game).
    Private Shared ReadOnly SupportedGames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "Thief 1", "Thief Gold", "Thief 2", "Thief 3", "Shock 2", "System Shock 2"}

    ' Columns shown first, when present; the rest follow in the order they appear in missions.desc.
    Private Shared ReadOnly LeadingColumns As String() = {"Title", "Author", "Game", "Release", "FName", "Version", "NewDark", "Lang"}

    Public Property ExistingMissions As List(Of String)
    Public Property FMFolders As List(Of String)
    Public ParseMissionCallback As Action(Of String)

    Private Sub UserControl_Load(sender As Object, e As EventArgs) Handles Me.Load
        Dim host As New ToolStripControlHost(chkHideExistingMissions)
        ToolStrip1.Items.Insert(5, host)
    End Sub

    Private Function NewWebClient() As WebClient
        Dim c As New WebClient With {.Encoding = Encoding.UTF8}
        c.Headers(HttpRequestHeader.UserAgent) = "TFMM (Thief Fan Mission Manager)"
        Return c
    End Function

#Region "Mission list"

    Private Async Sub btnLoadAvailableMissions_Click(sender As Object, e As EventArgs) Handles btnLoadAvailableMissions.Click
        gridMissions.DataSource = Nothing
        lblRowCount.Text = "Downloading Mission List. Please wait..."
        lblFilteredRowCount.Text = ""

        Dim s As String
        Try
            Using c As WebClient = NewWebClient()
                s = Await c.DownloadStringTaskAsync($"{BaseUrl}/missions.desc")
            End Using
        Catch ex As Exception
            lblRowCount.Text = "Could not download the mission list."
            MsgBox(ex.Message, MsgBoxStyle.Exclamation, "thiefmissions.com")
            Return
        End Try

        dt = ParseMissionList(s)
        dv = dt.DefaultView
        gridMissions.DataSource = dv
        If gridMissions.Columns.Contains("id") Then gridMissions.Columns("id").Visible = False
        lblRowCount.Text = $"Available Mission Count: {dt.Rows.Count}"
        ApplyFilter()
    End Sub

    ''' <summary>
    ''' missions.desc: a "[Id]" line starts each mission, followed by "Key = value" lines. Lines starting
    ''' with # are comments (including whole commented-out missions). A key that appears more than once
    ''' (e.g. Release) is joined with ", ". Missions marked Hidden or Unavailable, and games TFMM can't
    ''' play, are left out.
    ''' </summary>
    Private Shared Function ParseMissionList(text As String) As DataTable
        Dim table As New DataTable
        table.Columns.Add("id", GetType(String))
        For Each name As String In LeadingColumns
            table.Columns.Add(name, GetType(String))
        Next

        Dim current As Dictionary(Of String, String) = Nothing
        Dim addCurrent As Action =
            Sub()
                If current Is Nothing Then Return
                If current.ContainsKey("Hidden") OrElse current.ContainsKey("Unavailable") Then Return
                Dim game As String = Nothing
                If Not current.TryGetValue("Game", game) OrElse Not SupportedGames.Contains(game) Then Return
                Dim dr As DataRow = table.NewRow
                For Each kv As KeyValuePair(Of String, String) In current
                    If Not table.Columns.Contains(kv.Key) Then table.Columns.Add(kv.Key, GetType(String))
                    dr(kv.Key) = kv.Value
                Next
                table.Rows.Add(dr)
            End Sub

        For Each raw As String In text.Replace(vbCr, "").Split(ControlChars.Lf)
            Dim line As String = raw.Trim
            If line.Length = 0 OrElse line.StartsWith("#") OrElse line.StartsWith(";") Then Continue For
            If line.StartsWith("[") AndAlso line.EndsWith("]") Then
                addCurrent()
                Dim id As String = line.Substring(1, line.Length - 2).Trim
                current = If(id.Length > 0, New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {{"id", id}}, Nothing)
            ElseIf current IsNot Nothing Then
                Dim eq As Integer = line.IndexOf("="c)            'values (links) can contain "=" too
                If eq <= 0 Then Continue For
                Dim key As String = line.Substring(0, eq).Trim
                Dim val As String = line.Substring(eq + 1).Trim
                If current.ContainsKey(key) Then
                    current(key) &= ", " & val
                Else
                    current(key) = val
                End If
            End If
        Next
        addCurrent()                                              'the last mission in the file

        ' Drop leading columns the file didn't use.
        For Each name As String In LeadingColumns
            If table.AsEnumerable.All(Function(r) r.IsNull(name)) Then table.Columns.Remove(name)
        Next
        Return table
    End Function

    Private Sub txtFilter_TextChanged(sender As Object, e As EventArgs) Handles txtFilter.TextChanged, chkHideExistingMissions.CheckedChanged
        ApplyFilter()
    End Sub

    Private Sub ApplyFilter()
        If dt Is Nothing Then Return                              'list not loaded yet
        Dim parts As New List(Of String)
        Dim terms As String() = txtFilter.Text.Split(New Char() {" "c}, StringSplitOptions.RemoveEmptyEntries)
        If terms.Length > 0 Then
            Dim perColumn As New List(Of String)
            For Each c As DataColumn In dt.Columns
                Dim colName As String = c.ColumnName.Replace("]", "\]")
                perColumn.Add("(" & String.Join(" AND ", terms.Select(Function(t) $"[{colName}] LIKE '%{EscapeLike(t)}%'")) & ")")
            Next
            parts.Add("(" & String.Join(" OR ", perColumn) & ")")
        End If
        If chkHideExistingMissions.Checked AndAlso ExistingMissions IsNot Nothing AndAlso ExistingMissions.Count > 0 AndAlso dt.Columns.Contains("FName") Then
            parts.Add($"([FName] IS NULL OR [FName] NOT IN ({String.Join(",", ExistingMissions.Select(Function(s) $"'{s.Replace("'", "''")}'"))}))")
        End If
        dv.RowFilter = String.Join(" AND ", parts)
        lblFilteredRowCount.Text = $"Visible Mission Count: {dv.Count}"
    End Sub

    ''' <summary>Escapes a term for a DataView LIKE pattern: quotes doubled, wildcards bracketed.</summary>
    Private Shared Function EscapeLike(term As String) As String
        Dim sb As New StringBuilder
        For Each ch As Char In term
            Select Case ch
                Case "'"c : sb.Append("''")
                Case "["c, "]"c, "*"c, "%"c : sb.Append("["c).Append(ch).Append("]"c)
                Case Else : sb.Append(ch)
            End Select
        Next
        Return sb.ToString
    End Function

#End Region

#Region "Context menu"

    Dim clickedRowId As String = ""

    Private Sub gridMissions_MouseDown(sender As Object, e As MouseEventArgs) Handles gridMissions.MouseDown
        If (e.Button = MouseButtons.Right) Then
            Dim hit As DataGridView.HitTestInfo = gridMissions.HitTest(e.X, e.Y)
            If hit.Type = DataGridViewHitTestType.Cell Then
                gridMissions.Rows(hit.RowIndex).Cells(hit.ColumnIndex).Selected = True
                clickedRowId = gridMissions.Rows(hit.RowIndex).Cells("id").Value.ToString()
            Else
                clickedRowId = ""
            End If
        End If
    End Sub

    Private Function ClickedRow() As DataRow
        Return dt?.AsEnumerable.FirstOrDefault(Function(r) r.Field(Of String)("id") = clickedRowId)
    End Function

    Private Sub ViewMissionInfoToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles ViewMissionInfoToolStripMenuItem.Click
        Dim dr As DataRow = ClickedRow()
        If dr Is Nothing Then Return
        Dim sb As New StringBuilder()
        For Each col As DataColumn In dt.Columns
            Dim s As String = dr(col.ColumnName).ToString
            If s.Length > 0 Then sb.AppendLine($"{col.ColumnName}: {s}")
        Next
        MsgBox(sb.ToString, Nothing, "Mission Info")
    End Sub

    Private Sub ContextMenuStrip1_Opening(sender As Object, e As System.ComponentModel.CancelEventArgs) Handles ContextMenuStrip1.Opening
        e.Cancel = gridMissions.Rows.Count = 0 OrElse clickedRowId.Length = 0
    End Sub

#End Region

#Region "Download"

    ' A link to the file on the download page: href="/dl/<folder>/<file>" (or a full https:// link).
    Private Shared ReadOnly DownloadLink As New Regex("[""'](?<url>(?:https?://[^""']*?)?/dl/[^""']+)[""']", RegexOptions.IgnoreCase)

    Private Async Sub DownloadMissionToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles DownloadMissionToolStripMenuItem.Click
        Dim dr As DataRow = ClickedRow()
        If dr Is Nothing Then Return
        Dim fileUrl As Uri
        Try
            fileUrl = Await FindDownloadUrl(clickedRowId)
        Catch ex As Exception
            MsgBox(ex.Message, Nothing, "Can't download selected mission")
            Return
        End Try
        If fileUrl Is Nothing Then
            MsgBox("Mission not found on the server.", Nothing, "Can't download selected mission")
            Return
        End If

        ' File name from the link; the mission list's FName if the link doesn't end in one.
        Dim fileName As String = Uri.UnescapeDataString(Path.GetFileName(fileUrl.LocalPath))
        If Not Regex.IsMatch(fileName, "\.(zip|7z|rar)$", RegexOptions.IgnoreCase) AndAlso dt.Columns.Contains("FName") AndAlso Not dr.IsNull("FName") Then
            fileName = dr("FName").ToString
        End If
        fileName = String.Concat(fileName.Split(Path.GetInvalidFileNameChars()))
        If fileName.Length = 0 Then
            MsgBox("The server didn't give a file name for this mission.", Nothing, "Can't download selected mission")
            Return
        End If

        Dim fldr As String
        Using dlg As New dlgChooseDownloadLocation(FMFolders, If(dt.Columns.Contains("Game"), dr("Game").ToString, ""))
            If Not dlg.ShowDialog() = DialogResult.OK Then Return
            fldr = dlg.SelectedLocation
        End Using
        Dim target As String = Path.Combine(fldr, fileName)
        If File.Exists(target) Then
            MsgBox($"{fileName} is already in{vbCrLf}{fldr}", Nothing, "Download Mission")
            Return
        End If

        ' Download under a temporary name, so a Sync never picks up a half-written archive.
        Dim part As String = target & ".part"
        lblDownloadProgress.Text = $"Downloading {fileName}: "
        lblDownloadProgress.Visible = True
        progDownload.Value = 0
        progDownload.Visible = True
        Try
            Using c As WebClient = NewWebClient()
                AddHandler c.DownloadProgressChanged, Sub(s2 As Object, e2 As DownloadProgressChangedEventArgs) progDownload.Value = Math.Max(0, Math.Min(100, e2.ProgressPercentage))
                Await c.DownloadFileTaskAsync(fileUrl, part)
            End Using
            File.Move(part, target)
        Catch ex As Exception
            Try
                If File.Exists(part) Then File.Delete(part)
            Catch
            End Try
            MsgBox(ex.Message, Nothing, "Can't download selected mission")
            Return
        Finally
            lblDownloadProgress.Visible = False
            progDownload.Visible = False
        End Try

        ParseMissionCallback?.Invoke(target)                     'TFMM adds it to the list and says so
    End Sub

    ''' <summary>
    ''' download.cgi either redirects straight to the file or returns a page with a /dl/ link to it.
    ''' Handles both, without following the redirect (which would download the file as text).
    ''' </summary>
    Private Shared Async Function FindDownloadUrl(id As String) As Task(Of Uri)
        Dim pageUrl As New Uri($"{BaseUrl}/download.cgi?m={Uri.EscapeDataString(id)}")
        Dim req As HttpWebRequest = CType(WebRequest.Create(pageUrl), HttpWebRequest)
        req.AllowAutoRedirect = False
        req.UserAgent = "TFMM (Thief Fan Mission Manager)"
        Dim resp As HttpWebResponse
        Try
            resp = CType(Await req.GetResponseAsync(), HttpWebResponse)
        Catch ex As WebException When TypeOf ex.Response Is HttpWebResponse
            resp = CType(ex.Response, HttpWebResponse)
        End Try
        Using resp
            Dim status As Integer = CInt(resp.StatusCode)
            If status >= 300 AndAlso status < 400 Then
                Dim location As String = resp.Headers(HttpResponseHeader.Location)
                Return If(String.IsNullOrEmpty(location), Nothing, New Uri(pageUrl, location))
            End If
            If status <> 200 Then Return Nothing
            If Not (resp.ContentType IsNot Nothing AndAlso resp.ContentType.StartsWith("text/", StringComparison.OrdinalIgnoreCase)) Then
                Return pageUrl                                    'the page is the file itself
            End If
            Dim html As String
            Using sr As New StreamReader(resp.GetResponseStream())
                html = Await sr.ReadToEndAsync()
            End Using
            Dim m As Match = DownloadLink.Match(html)
            Return If(m.Success, New Uri(pageUrl, WebUtility.HtmlDecode(m.Groups("url").Value)), Nothing)
        End Using
    End Function

#End Region

End Class
