Imports System.Windows.Forms
Imports System.IO
Imports Microsoft.WindowsAPICodePack.Dialogs

Public Class dlgSettings

    Dim tmpLstFMDirs As List(Of String)

    Private Sub OK_Button_Click(ByVal sender As System.Object, ByVal e As System.EventArgs) Handles OK_Button.Click
        ' Update the existing list in place: plugins hold a reference to it.
        fmselCfg.lstFMDirs.Clear()
        fmselCfg.lstFMDirs.AddRange(tmpLstFMDirs)
        OpenMissionNotesDefault = chkOpenMissionNotesDefault.Checked
        ReturnToTFMMDefault = chkReturnToTFMMDefault.Checked
        MaxCashDefault = chkMaxCashDefault.Checked
        SS2GameExe = txtGameExeSS2.Text
        T1GameExe = txtGameExeT1.Text
        T2GameExe = txtGameExeT2.Text
        T3GameExe = txtGameExeT3.Text
        SS2InstallDir = txtInstallDirSS2.Text.Trim
        T1InstallDir = txtInstallDirT1.Text.Trim
        T2InstallDir = txtInstallDirT2.Text.Trim
        T3InstallDir = txtInstallDirT3.Text.Trim
        SaveFMSelCfg()
        Me.DialogResult = System.Windows.Forms.DialogResult.OK
        Me.Close()
    End Sub

    Private Sub Cancel_Button_Click(ByVal sender As System.Object, ByVal e As System.EventArgs) Handles Cancel_Button.Click
        Me.DialogResult = System.Windows.Forms.DialogResult.Cancel
        Me.Close()
    End Sub

    Private Sub dlgSettings_Load(sender As Object, e As EventArgs) Handles Me.Load
        If GameVersion = "T3" Then
            GroupBox1.Text = "Modify these settings in SneakyOptions.ini"
            lblFmPath.Text = "InstallPath"
            lblModPath.Text = "ModPaths"
        Else
            GroupBox1.Text = "Modify these settings in cam_mod.ini"
            lblFmPath.Text = "fm_path"
            lblModPath.Text = "mod_path"
        End If
        txtFmPath.Text = FMRootPath
        txtModPath.Text = ModExcludePaths
        txtGameExeSS2.Text = SS2GameExe
        txtGameExeT1.Text = T1GameExe
        txtGameExeT2.Text = T2GameExe
        txtGameExeT3.Text = T3GameExe
        txtInstallDirSS2.Text = SS2InstallDir
        txtInstallDirT1.Text = T1InstallDir
        txtInstallDirT2.Text = T2InstallDir
        txtInstallDirT3.Text = T3InstallDir
        ToolTip1.SetToolTip(grpInstallDirs, "Each mission gets its own folder in here when you first play it. Leave a game blank to keep using its fm_path.")
        ' Button shown next to fm_path when it doesn't match this game's install folder.
        _fmPathBoxWidth = txtFmPath.Width
        btnMatchFmPath = New Button With {.Width = 110, .Height = txtFmPath.Height + 2, .Visible = False}
        btnMatchFmPath.Location = New System.Drawing.Point(txtFmPath.Left + _fmPathBoxWidth - btnMatchFmPath.Width, txtFmPath.Top - 1)
        GroupBox1.Controls.Add(btnMatchFmPath)
        UpdateFmPathWarning()
        ' Bottom left, on the OK/Cancel row (below the default checkboxes).
        Dim btnSetupGuide As New Button With {.Text = "Setup Guide", .AutoSize = True,
                                              .Anchor = AnchorStyles.Bottom Or AnchorStyles.Left}
        btnSetupGuide.Location = New System.Drawing.Point(12, TableLayoutPanel1.Top + 3)
        AddHandler btnSetupGuide.Click, Sub(sndr As Object, ee As EventArgs) OpenSetupGuide()
        Controls.Add(btnSetupGuide)
        ToolTip1.SetToolTip(btnSetupGuide, "Step-by-step instructions for connecting the games to TFMM.")
        tmpLstFMDirs = New List(Of String)(fmselCfg.lstFMDirs)    'a copy, so Cancel discards changes
        lstFMDirs.DataSource = tmpLstFMDirs
        chkOpenMissionNotesDefault.Checked = OpenMissionNotesDefault
        chkReturnToTFMMDefault.Checked = ReturnToTFMMDefault
        chkMaxCashDefault.Checked = MaxCashDefault
    End Sub

    Private Sub btnAddDir_Click(sender As Object, e As EventArgs) Handles btnAddDir.Click
        Dim ChosenFolders As IEnumerable(Of String) = Nothing
        If GetFolderChoice(ChosenFolders, "Select 1 or more " & GameName & " Fan Mission Archive Folder(s)", True) Then
            For Each s As String In ChosenFolders
                s = GetUniversalName(s)
                If Not tmpLstFMDirs.Contains(s) Then
                    tmpLstFMDirs.Add(s)
                    tmpLstFMDirs.Sort()
                End If
            Next
            lstFMDirs.DataSource = Nothing
            lstFMDirs.DataSource = tmpLstFMDirs
        End If
    End Sub

    Private Sub btnRemoveDir_Click(sender As Object, e As EventArgs) Handles btnRemoveDir.Click
        For Each o As Object In lstFMDirs.SelectedItems
            tmpLstFMDirs.Remove(o)
        Next
        lstFMDirs.DataSource = Nothing
        lstFMDirs.DataSource = tmpLstFMDirs
    End Sub

    Private Sub btnGameExe_Click(sender As Object, e As EventArgs) Handles btnGameExeSS2.Click, btnGameExeT1.Click, btnGameExeT2.Click, btnGameExeT3.Click
        Dim Title As String = ""
        Dim tb As TextBox = Nothing
        Select Case CType(sender, Button).Name.Replace("btnGameExe", "")
            Case "SS2"
                Title = "System Shock 2"
                tb = txtGameExeSS2
            Case "T1"
                Title = "Thief 1/Gold"
                tb = txtGameExeT1
            Case "T2"
                Title = "Thief 2"
                tb = txtGameExeT2
            Case "T3"
                Title = "Thief 3"
                tb = txtGameExeT3
        End Select
        Dim GameExe As String = ""
        With New CommonOpenFileDialog() With {.IsFolderPicker = False, .Multiselect = False, .Title = "Select Game EXE for " & Title}
            If .ShowDialog = CommonFileDialogResult.Ok Then GameExe = .FileName
        End With
        If GameExe <> "" Then tb.Text = GameExe
    End Sub

    Private Sub txtGameExe_DragEnter(sender As Object, e As DragEventArgs) Handles txtGameExeSS2.DragEnter, txtGameExeT1.DragEnter, txtGameExeT2.DragEnter, txtGameExeT3.DragEnter, lstFMDirs.DragEnter, txtInstallDirSS2.DragEnter, txtInstallDirT1.DragEnter, txtInstallDirT2.DragEnter, txtInstallDirT3.DragEnter
        If e.Data.GetDataPresent(DataFormats.FileDrop) Then
            e.Effect = DragDropEffects.All
        Else
            e.Effect = DragDropEffects.None
        End If
    End Sub

    Private Sub txtGameExeSS2_DragDrop(sender As Object, e As DragEventArgs) Handles txtGameExeSS2.DragDrop, txtGameExeT1.DragDrop, txtGameExeT2.DragDrop, txtGameExeT3.DragDrop
        Dim dropped As String = e.Data.GetData(DataFormats.FileDrop, False)(0)
        If File.Exists(dropped) AndAlso dropped.ToLower.EndsWith(".exe") Then
            CType(sender, TextBox).Text = dropped
        Else
            MsgBox("Only EXE files are allowed to be dropped here.", MsgBoxStyle.Information)
        End If
    End Sub

    Private Sub btnInstallDir_Click(sender As Object, e As EventArgs) Handles btnInstallDirSS2.Click, btnInstallDirT1.Click, btnInstallDirT2.Click, btnInstallDirT3.Click
        Dim game As String = CType(sender, Button).Name.Replace("btnInstallDir", "")
        Dim tb As TextBox = CType(Controls.Find("txtInstallDir" & game, True)(0), TextBox)
        Dim ChosenFolders As IEnumerable(Of String) = Nothing
        Dim initial As String = If(tb.Text.Trim <> "" AndAlso Directory.Exists(tb.Text.Trim), tb.Text.Trim, Nothing)
        If GetFolderChoice(ChosenFolders, "Select the folder " & game & " missions are unzipped into", False, initial) Then
            tb.Text = ChosenFolders(0)
        End If
    End Sub

    Private WithEvents btnMatchFmPath As Button
    Private _fmPathBoxWidth As Integer

    ''' <summary>
    ''' The install folder typed in this dialog for the game that's running.
    ''' </summary>
    Private Function CurrentInstallDirText() As String
        Select Case GameVersion
            Case "SS2" : Return txtInstallDirSS2.Text.Trim
            Case "T1" : Return txtInstallDirT1.Text.Trim
            Case "T2" : Return txtInstallDirT2.Text.Trim
            Case "T3" : Return txtInstallDirT3.Text.Trim
            Case Else : Return ""
        End Select
    End Function

    ''' <summary>
    ''' Highlights fm_path when it isn't the install folder, and offers to fix cam_mod.ini.
    ''' </summary>
    Private Sub UpdateFmPathWarning() Handles txtInstallDirSS2.TextChanged, txtInstallDirT1.TextChanged, txtInstallDirT2.TextChanged, txtInstallDirT3.TextChanged
        If btnMatchFmPath Is Nothing Then Exit Sub   'still loading
        Dim dir As String = CurrentInstallDirText()
        Dim mismatch As Boolean = dir <> "" AndAlso Not SameFolder(dir, FMRootPath)
        btnMatchFmPath.Visible = mismatch
        btnMatchFmPath.Enabled = True
        btnMatchFmPath.Text = "Use install folder"
        txtFmPath.Width = If(btnMatchFmPath.Visible, _fmPathBoxWidth - btnMatchFmPath.Width - 6, _fmPathBoxWidth)
        txtFmPath.BackColor = If(mismatch, System.Drawing.Color.MistyRose, System.Drawing.SystemColors.Control)
        Dim tip As String = ""
        If mismatch Then
            tip = GameName & " looks for fan missions here, but TFMM installs them into " & dir & "." & vbCrLf &
                  "Some game versions ignore the folder TFMM passes at launch and start the original missions instead." & vbCrLf &
                  "Click 'Use install folder' to set " & GameFmSettingName & " in " & If(GameVersion = "T3", "SneakyOptions.ini", "cam_mod.ini") & "."
        End If
        ToolTip1.SetToolTip(txtFmPath, tip)
    End Sub

    Private Sub btnMatchFmPath_Click(sender As Object, e As EventArgs) Handles btnMatchFmPath.Click
        Dim dir As String = CurrentInstallDirText()
        Dim cfgFile As String = GameFmConfigPath
        If cfgFile = "" AndAlso GameVersion = "T3" Then
            ' Sneaky Upgrade can keep it anywhere (e.g. <saves>\Options): ask once and remember.
            MsgBox("TFMM couldn't find SneakyOptions.ini. Please point to it (it's usually in Sneaky Upgrade's Options folder, next to Options.ini).", MsgBoxStyle.Information)
            Using ofd As New OpenFileDialog With {.Title = "Locate SneakyOptions.ini", .Filter = "SneakyOptions.ini|SneakyOptions.ini|Ini files (*.ini)|*.ini", .FileName = "SneakyOptions.ini"}
                If ofd.ShowDialog(Me) <> DialogResult.OK Then Exit Sub
                SneakyOptionsPath = ofd.FileName
                SaveFMSelCfg()
            End Using
            cfgFile = GameFmConfigPath
        End If
        If cfgFile = "" Then
            MsgBox("Couldn't find " & GameName & "'s settings file." & vbCrLf & vbCrLf &
                   "Set the FM folder by hand to:" & vbCrLf & dir, MsgBoxStyle.Exclamation)
            Exit Sub
        End If
        Dim cfgName As String = Path.GetFileName(cfgFile)
        If MsgBox("Set " & GameFmSettingName & " in " & GameName & "'s " & cfgName & " to:" & vbCrLf & dir & vbCrLf & vbCrLf &
                  "File: " & cfgFile & vbCrLf &
                  "A backup is saved next to it as " & cfgName & ".tfmm.bak. The change takes effect the next time you start " & GameName & ".",
                  MsgBoxStyle.Question Or MsgBoxStyle.YesNo, "Update " & cfgName) <> MsgBoxResult.Yes Then Exit Sub
        Try
            Directory.CreateDirectory(dir)          'NewDark ignores an fm_path that doesn't exist
            SetGameFmFolder(dir)
            ' Keep this game's install folder setting in step with what was just written.
            Select Case GameVersion
                Case "SS2" : SS2InstallDir = dir
                Case "T1" : T1InstallDir = dir
                Case "T2" : T2InstallDir = dir
                Case "T3" : T3InstallDir = dir
            End Select
            SaveFMSelCfg()
            btnMatchFmPath.Enabled = False
            btnMatchFmPath.Text = "Updated"
            MsgBox(cfgName & " updated. Restart " & GameName & " for it to take effect.", MsgBoxStyle.Information)
        Catch ex As Exception
            WriteLog("Updating " & cfgFile & " failed: " & ex.ToString)
            MsgBox("Could not update " & cfgFile & ":" & vbCrLf & ex.Message & vbCrLf & vbCrLf &
                   "To do it by hand, set this line in " & cfgName & ":" & vbCrLf &
                   If(GameVersion = "T3", "[Loader]  InstallPath=" & dir, "fm_path " & dir), MsgBoxStyle.Exclamation)
        End Try
    End Sub

    Private Sub txtInstallDir_DragDrop(sender As Object, e As DragEventArgs) Handles txtInstallDirSS2.DragDrop, txtInstallDirT1.DragDrop, txtInstallDirT2.DragDrop, txtInstallDirT3.DragDrop
        Dim dropped As String = e.Data.GetData(DataFormats.FileDrop, False)(0)
        If Directory.Exists(dropped) Then
            CType(sender, TextBox).Text = dropped
        Else
            MsgBox("Only folders can be dropped here.", MsgBoxStyle.Information)
        End If
    End Sub

    Private Sub lstFMDirs_DragDrop(sender As Object, e As DragEventArgs) Handles lstFMDirs.DragDrop
        Dim dropped As IEnumerable(Of String) = e.Data.GetData(DataFormats.FileDrop, False)
        Dim MsgShown As Boolean = False
        For Each s As String In dropped
            s = GetUniversalName(s)
            If Directory.Exists(s) Then
                If Not tmpLstFMDirs.Contains(s) Then
                    tmpLstFMDirs.Add(s)
                    tmpLstFMDirs.Sort()
                End If
            Else
                If Not MsgShown Then
                    MsgBox("Only directories are allowed to be dropped here. One or more dropped files were not added.", MsgBoxStyle.Information)
                    MsgShown = True
                End If
            End If
        Next
        lstFMDirs.DataSource = Nothing
        lstFMDirs.DataSource = tmpLstFMDirs
    End Sub

End Class
