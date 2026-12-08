Imports System.Text.RegularExpressions
Imports System.Windows.Forms

Public Class dlgChooseDownloadLocation

    Public Property SelectedLocation As String

    Private ReadOnly lst As List(Of String)
    Private ReadOnly game As String

    ' The folder picked last for each game in this session; wins over the name guess.
    Private Shared ReadOnly LastChoice As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

    ' Folder names that suggest a game (matched as whole words, e.g. "T2 Missions", "Thief 2 FMs").
    Private Shared ReadOnly GamePatterns As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
        {"Thief 1", "\b(T1|TG|Thief ?1|Thief ?Gold|TDP|Dark ?Project)\b"},
        {"Thief Gold", "\b(T1|TG|Thief ?1|Thief ?Gold|TDP|Dark ?Project)\b"},
        {"Thief 2", "\b(T2|Thief ?2|TMA|Metal ?Age)\b"},
        {"Thief 3", "\b(T3|Thief ?3|TDS|Deadly ?Shadows)\b"},
        {"Shock 2", "\b(SS2|Shock ?2)\b"},
        {"System Shock 2", "\b(SS2|Shock ?2)\b"}}

    ''' <param name="FMLocations">TFMM's fan mission archive folders.</param>
    ''' <param name="gameName">The mission's Game value from thiefmissions.com, used to preselect a folder.</param>
    Public Sub New(FMLocations As List(Of String), Optional gameName As String = "")
        InitializeComponent()
        lst = FMLocations
        game = If(gameName, "")
    End Sub

    Private Sub dlgChooseDownloadLocation_Load(sender As Object, e As EventArgs) Handles Me.Load
        cboLocations.DataSource = lst
        Dim index As Integer = GuessFolderIndex()
        If index >= 0 Then cboLocations.SelectedIndex = index
        SelectedLocation = TryCast(cboLocations.SelectedItem, String)
    End Sub

    ''' <summary>The last folder chosen for this game, else the first folder whose name matches the game.</summary>
    Private Function GuessFolderIndex() As Integer
        If lst Is Nothing OrElse lst.Count = 0 Then Return -1
        Dim last As String = Nothing
        If LastChoice.TryGetValue(game, last) Then
            Dim i As Integer = lst.FindIndex(Function(f) String.Equals(f, last, StringComparison.OrdinalIgnoreCase))
            If i >= 0 Then Return i
        End If
        Dim pattern As String = Nothing
        If Not GamePatterns.TryGetValue(game, pattern) Then Return -1
        Dim rx As New Regex(pattern, RegexOptions.IgnoreCase)
        ' The folder's own name first ("T2 Missions"), then anywhere in the path ("...\Thief 2\FMs").
        Dim byName As Integer = lst.FindIndex(Function(f) rx.IsMatch(IO.Path.GetFileName(f.TrimEnd("\"c))))
        Return If(byName >= 0, byName, lst.FindIndex(Function(f) rx.IsMatch(f)))
    End Function

    Private Sub OK_Button_Click(ByVal sender As System.Object, ByVal e As System.EventArgs) Handles OK_Button.Click
        If game.Length > 0 AndAlso Not String.IsNullOrEmpty(SelectedLocation) Then LastChoice(game) = SelectedLocation
        Me.DialogResult = System.Windows.Forms.DialogResult.OK
        Me.Close()
    End Sub

    Private Sub Cancel_Button_Click(ByVal sender As System.Object, ByVal e As System.EventArgs) Handles Cancel_Button.Click
        Me.DialogResult = System.Windows.Forms.DialogResult.Cancel
        Me.Close()
    End Sub

    Private Sub cboLocations_SelectedIndexChanged(sender As Object, e As EventArgs) Handles cboLocations.SelectedIndexChanged
        SelectedLocation = TryCast(cboLocations.SelectedItem, String)
    End Sub
End Class
