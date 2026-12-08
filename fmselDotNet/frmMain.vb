Imports System.Collections.Specialized
Imports System.ComponentModel
Imports System.Drawing
Imports System.Globalization
Imports System.IO
Imports System.Text.RegularExpressions
Imports System.Windows.Forms
Imports PluginContracts
Imports ArchiveIO = BoycoT.TFMM.ArchiveIO
Imports System.Linq

Public Class frmMain
    Inherits Form

    ''' <summary>
    ''' Plugin Name, Plugin
    ''' </summary>
    Dim _Plugins As Dictionary(Of String, IPlugin)

    Dim WithEvents cbMaxCash As CheckBox
    Dim WithEvents cbReturnToTFMM As CheckBox
    Dim WithEvents cbOpenMissionNotes As CheckBox
    Dim WithEvents mnuRescanDetails As ToolStripMenuItem
    Dim WithEvents mnuRereadText As ToolStripMenuItem
    Private Const UserCfg As String = "USER.CFG"

    Private Sub frmMain_Load(sender As Object, e As EventArgs) Handles Me.Load
        If Not Directory.Exists(logDir) Then Directory.CreateDirectory(logDir)
        log("frmMain_Load")
        Application.EnableVisualStyles()
        Icon = System.Drawing.Icon.ExtractAssociatedIcon(Process.GetCurrentProcess.MainModule.FileName)
        btnPlay.Image = GetIcon(GameVersion)
        mnuPlayFanMission.Image = GetIcon(GameVersion)
        cmnuPlayFanMission.Image = GetIcon(GameVersion)
        btnPlayOriginalMissions.Image = GetIcon(GameVersion)
        mnuPlayOriginalMissions.Image = GetIcon(GameVersion)
        cmnuPlayOriginalMissions.Image = GetIcon(GameVersion)
        Text = GameName & " Fan Mission Selector"

        If Not File.Exists(cfgFile) Then SettingsToolStripMenuItem1_Click(Nothing, Nothing)
        LoadFMSelCfg()
        InitializeDb()

        ImportMissionNotes()

        gridFMs.Columns.RemoveAt(cols.Rating)
        gridFMs.Columns.Insert(cols.Rating, New RatingColumn With {.HeaderText = "Rating", .DataPropertyName = .HeaderText, .Name = "colRating", .SortMode = DataGridViewColumnSortMode.Automatic})
        ' Details read from the .mis files. Added here (indexes cols.NewDark / cols.Scripts), shown after Completed.
        gridFMs.AutoGenerateColumns = False
        gridFMs.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "colNewDark", .HeaderText = "NewDark", .DataPropertyName = "NewDark", .ReadOnly = True, .Width = 60,
                            .ToolTipText = "Built with NewDark (needs NewDark to play). Blank doesn't guarantee it runs without it."})
        gridFMs.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "colScripts", .HeaderText = "Scripts", .DataPropertyName = "Scripts", .ReadOnly = True, .Width = 120,
                            .ToolTipText = "Custom script modules the mission loads (beyond the game's own)."})
        gridFMs.Columns(cols.NewDark).DisplayIndex = gridFMs.Columns(cols.Completed).DisplayIndex + 1
        gridFMs.Columns(cols.Scripts).DisplayIndex = gridFMs.Columns(cols.NewDark).DisplayIndex + 1
        gridFMs.DataSource = dvMissions
        UpdateCounts()

        mnuOnlyGameMissions.Text = String.Format(mnuOnlyGameMissions.Text, GameVersion)
        mnuAllMissions.Checked = ViewAllMissions
        mnuOnlyGameMissions.Checked = Not ViewAllMissions
        gridFMs.Columns.Item(cols.Ver).Visible = ViewAllMissions

        log("GameVersion: " & GameVersion)
        If GameVersion = "T1" Then
            For Each s As String In My.Settings.T1OrigMissions
                btnPlayOriginalMissions.DropDownItems.Add(s)
                mnuPlayOriginalMissions.DropDownItems.Add(s)
                cmnuPlayOriginalMissions.DropDownItems.Add(s)
            Next
        ElseIf GameVersion = "T2" Then
            For Each s As String In My.Settings.T2OrigMissions
                btnPlayOriginalMissions.DropDownItems.Add(s)
                mnuPlayOriginalMissions.DropDownItems.Add(s)
                cmnuPlayOriginalMissions.DropDownItems.Add(s)
            Next
        End If

        If GameVersion = "T1" Or GameVersion = "T2" Then
            'Add checkbox to status strip
            cbMaxCash = New CheckBox With {.Text = "Max Cash"}
            ToolStrip1.Items.Add(New ToolStripControlHost(cbMaxCash) With {.Alignment = ToolStripItemAlignment.Right})
            mnuMaxCash.Visible = True
            MakeBakup(Path.Combine(GamePath, UserCfg))
        End If

        cbReturnToTFMM = New CheckBox With {.Text = "Return to TFMM"}
        ToolStrip1.Items.Add(New ToolStripControlHost(cbReturnToTFMM) With {.Alignment = ToolStripItemAlignment.Right})

        cbOpenMissionNotes = New CheckBox With {.Text = "Open Mission Notes"}
        ToolStrip1.Items.Add(New ToolStripControlHost(cbOpenMissionNotes) With {.Alignment = ToolStripItemAlignment.Right})

        mnuRescanDetails = New ToolStripMenuItem("Rescan Mission Details") With {
            .ToolTipText = "Read NewDark and Scripts info for missions synced by an older version of TFMM."}
        FileToolStripMenuItem.DropDownItems.Insert(FileToolStripMenuItem.DropDownItems.IndexOf(ToolStripMenuItem1), mnuRescanDetails)
        mnuRereadText = New ToolStripMenuItem("Re-read Mission Text") With {
            .ToolTipText = "Fix names, authors and readmes where accented letters show as '?' (read by an older version of TFMM)."}
        FileToolStripMenuItem.DropDownItems.Insert(FileToolStripMenuItem.DropDownItems.IndexOf(ToolStripMenuItem1), mnuRereadText)

        Dim mnuSetupGuide As New ToolStripMenuItem("Setup Guide") With {.ShortcutKeys = Keys.F1}
        AddHandler mnuSetupGuide.Click, Sub(sndr As Object, ee As EventArgs) OpenSetupGuide()
        HelpToolStripMenuItem.DropDownItems.Insert(0, mnuSetupGuide)

        SetMenuItemVisibility()

        If gridFMs.RowCount > 0 Then
            gridFMs.Item(cols.FileName, 0).Selected = True
            gridFMs_CellClick(Nothing, New DataGridViewCellEventArgs(cols.FileName, 0))
        End If

        AddHandler dtMissions.RowChanged, AddressOf dtMissions_RowChanged
        AddHandler dvMissions.ListChanged, Sub(sndr As Object, ee As ListChangedEventArgs) UpdateCounts()
        AddHandler SyncInfo, AddressOf SyncInfoEventHandler

        LoadPlugins()
    End Sub

    Private Sub LoadPlugins()
        _Plugins = New Dictionary(Of String, IPlugin)

        Dim PluginPath As String = Path.Combine(GetDLLPath, "Plugins")
        Dim PluginDllSrc As New FileInfo(Path.Combine(GetDLLPath, "PluginContracts.dll"))
        Dim PluginDllDest As New FileInfo(Path.Combine(PluginPath, "PluginContracts.dll"))

        If Not Directory.Exists(PluginPath) Then Directory.CreateDirectory(PluginPath)
        ' Copy when missing or different. LastWriteTime survives a copy; CreationTime does not
        ' change when a rebuild overwrites the source, so it never detected updates.
        If PluginDllSrc.Exists AndAlso (Not PluginDllDest.Exists OrElse PluginDllDest.LastWriteTimeUtc <> PluginDllSrc.LastWriteTimeUtc) Then
            Try
                PluginDllSrc.CopyTo(PluginDllDest.FullName, True)
            Catch ex As Exception
                log("Could not update " & PluginDllDest.FullName & ": " & ex.Message)
            End Try
        End If

        Dim Plugins As ICollection(Of IPlugin) = Nothing
        Try
            Plugins = PluginLoader(Of IPlugin).LoadPlugins(PluginPath, "TFMM Plugin")
        Catch ex As Exception
            log("Loading plugins failed: " & ex.ToString)
            Exit Sub
        End Try
        If Plugins Is Nothing Then Exit Sub
        Dim lst As New List(Of String)(dtMissions.AsEnumerable.Select(Function(row) CType(row("FileName"), String)))
        If Plugins.Count > 0 Then
            For Each Plugin As IPlugin In Plugins
                log($"Loading Plugin: {Plugin.PluginName}")
                Plugin.ExistingMissionList = lst
                Plugin.FMFolders = lstFMDirs
                Plugin.ParseMissionCallback = Sub(s As String)
                                                  Dim mi As BoycoT.TFMM.MissionInfo = ParseMissionFile(s).Result
                                                  If mi.ArchiveFile IsNot Nothing AndAlso mi.rowid > 0 Then
                                                      AddDataRow(mi)                  'show the new mission without a restart
                                                      lst.Add(mi.ArchiveFile.Name)    'plugin's "hide existing" uses this list
                                                  End If
                                                  MsgBox(If(String.IsNullOrEmpty(mi.Title), Path.GetFileName(s), mi.Title))
                                              End Sub

                _Plugins.Add(Plugin.PluginName, Plugin)

                Dim u As UserControl = Plugin.PluginWindow
                u.Dock = DockStyle.Fill
                Dim t As TabPage = New TabPage(Plugin.PluginName)
                t.Controls.Add(u)
                tabsMain.TabPages.Add(t)
            Next
        End If
    End Sub

    Private Sub SetMenuItemVisibility()
        For Each mi As ToolStripMenuItem In SwitchGameToolStripMenuItem.DropDownItems
            mi.Visible = Not mi.Name.StartsWith(GameVersion)
        Next
        cbReturnToTFMM.Checked = ReturnToTFMMDefault
        mnuReturnToTFMM.Checked = ReturnToTFMMDefault
        cbOpenMissionNotes.Checked = OpenMissionNotesDefault
        mnuOpenMissionNotes.Checked = OpenMissionNotesDefault
        If cbMaxCash IsNot Nothing Then
            cbMaxCash.Checked = MaxCashDefault
            mnuMaxCash.Checked = MaxCashDefault
        End If
    End Sub

    Private Sub SwitchGame(sender As Object, e As EventArgs) Handles SS2ToolStripMenuItem.Click, T1GoldToolStripMenuItem.Click, T2ToolStripMenuItem.Click, T3ToolStripMenuItem.Click
        Dim si As New ProcessStartInfo
        Dim fi As FileInfo = Nothing
        With CType(sender, ToolStripMenuItem)
            Select Case .Name.Substring(0, 2)
                Case "SS" : If SS2GameExe <> "" Then fi = New FileInfo(SS2GameExe)
                Case "T1" : If T1GameExe <> "" Then fi = New FileInfo(T1GameExe)
                Case "T2" : If T2GameExe <> "" Then fi = New FileInfo(T2GameExe)
                Case "T3" : If T3GameExe <> "" Then fi = New FileInfo(T3GameExe)
            End Select
        End With
        If fi IsNot Nothing Then
            si.FileName = fi.Name
            si.WorkingDirectory = fi.DirectoryName
            Process.Start(si)
            Close()
        Else
            MsgBox("Configure Game EXE's in settings.", vbExclamation)
        End If
    End Sub

    Private Sub MakeBakup(Filename As String)
        With New FileInfo(Filename)
            If File.Exists(.FullName.bak) Then
                File.Copy(.FullName.bak, .FullName, True)
            ElseIf File.Exists(.FullName) Then
                If File.Exists(.FullName.tfmm) Then
                    If ContainsOnlyTfmmSettings(.FullName) Then
                        File.Delete(.FullName)      'TFMM created it, remove it again
                    Else
                        ' Someone has put their own settings in since: it's theirs now, back it up instead.
                        File.Delete(.FullName.tfmm)
                        File.Copy(.FullName, .FullName.bak, True)
                    End If
                Else
                    File.Copy(.FullName, .FullName.bak, True)
                End If
            Else
                File.WriteAllText(.FullName.tfmm, "This file was added by TFMM and is a flag indicating that " & .Name & " was added by TFMM and should be deleted. Make sense?")
            End If
        End With
    End Sub

    ''' <summary>
    ''' True if every line in the file is one TFMM writes itself (cash_bonus / starting_mission).
    ''' </summary>
    Private Function ContainsOnlyTfmmSettings(Filename As String) As Boolean
        For Each line As String In File.ReadAllLines(Filename)
            Dim t As String = line.Trim.ToLowerInvariant
            If t = "" Then Continue For
            If Not (t.StartsWith("cash_bonus ") OrElse t.StartsWith("starting_mission ")) Then Return False
        Next
        Return True
    End Function

    Private Sub txtFilter_Enter(sender As Object, e As EventArgs) Handles txtFilter.Enter
        txtFilter.BackColor = Drawing.Color.LightYellow
    End Sub

    Private Sub txtFilter_Leave(sender As Object, e As EventArgs) Handles txtFilter.Leave
        txtFilter.BackColor = Nothing
    End Sub

    Private Sub txtFilter_TextChanged(sender As Object, e As EventArgs) Handles txtFilter.TextChanged
        gridFMs.ClearSelection()
        Dim ss As String() = txtFilter.Text.Split({" "c}, StringSplitOptions.RemoveEmptyEntries)
        Dim fltr As String = "("
        If Not ViewAllMissions Then fltr = "(Ver = '" & GameVersion & "') AND " & fltr
        If ss.Count > 0 Then
            For Each s As String In ss
                Dim t As String = s.EscapeLike
                fltr &= "(Filename LIKE '%" & t & "%' OR MissionName LIKE '%" & t & "%' OR Author LIKE '%" & t & "%' OR FileTypes LIKE '%" & t & "%' OR Scripts LIKE '%" & t & "%') AND "
            Next
        Else
            fltr &= "1=1"
        End If
        fltr = fltr.TrimEnd({" "c, "D"c, "N"c, "A"c}) & ")"
        dvMissions.RowFilter = fltr
        txtFilter.Focus()
    End Sub

    ''' <summary>
    ''' Saves a pending grid edit. Editing a cell only changes the row's DataRowView; the change reaches the
    ''' DataRow (and dtMissions_RowChanged saves it) when the row is left or the edit is ended here, so
    ''' an edit on the current row was lost if the window was closed straight after it.
    ''' </summary>
    Private Sub CommitGridEdits()
        Try
            gridFMs.EndEdit()
            If gridFMs.DataSource IsNot Nothing Then BindingContext(gridFMs.DataSource).EndCurrentEdit()
        Catch ex As Exception
            log("CommitGridEdits: " & ex.ToString)
        End Try
    End Sub

    Private Sub frmMain_FormClosing(sender As Object, e As FormClosingEventArgs) Handles Me.FormClosing
        CommitGridEdits()
    End Sub

    Private Sub mnuExitGame_Click(sender As Object, e As EventArgs) Handles mnuExitGame.Click
        log("mnuExitGame_Click")
        CommitGridEdits()
        Close()
    End Sub

    Private Sub AboutToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles AboutToolStripMenuItem.Click
        log("AboutToolStripMenuItem_Click")
        With New AboutBox1
            .ShowDialog()
        End With
    End Sub

    Private Sub SettingsToolStripMenuItem1_Click(sender As Object, e As EventArgs) Handles SettingsToolStripMenuItem1.Click
        log("SettingsToolStripMenuItem1_Click")
        With New dlgSettings
            If .ShowDialog(Me) = DialogResult.OK Then
                LoadFMSelCfg()
                SetMenuItemVisibility()
            End If
        End With
    End Sub

    Private _installing As Boolean = False

    Private Async Sub btnPlay_ButtonClick(sender As Object, e As EventArgs) Handles btnPlay.ButtonClick, mnuPlayFanMission.Click, cmnuPlayFanMission.Click
        Dim name As String = If(TypeOf sender Is ToolStripSplitButton, CType(sender, ToolStripSplitButton).Name, CType(sender, ToolStripMenuItem).Name)
        log("btnPlay_ButtonClick (" & name & ")")
        If _installing Then Exit Sub
        CommitGridEdits()
        If gridFMs.SelectedCells.Count = 0 Then Exit Sub

        ' Read everything from the UI here, on the UI thread.
        Dim row As DataGridViewRow = GetSelectedGridRow()
        Dim ver As String = row.Cells(cols.Ver).Value.ToString
        If ver <> GameVersion Then
            MsgBox("The selected mission is a " & ver & " mission. It cannot run in " & GameName, MsgBoxStyle.Information)
            Exit Sub
        End If
        Dim installFolder As String = row.Cells(cols.InstallFolder).Value.ToString
        Dim sourceZip As String = Path.Combine(row.Cells(cols.Directory).Value.ToString, row.Cells(cols.FileName).Value.ToString)
        Dim destFldr As String = Path.Combine(InstallRoot, installFolder)

        If cbOpenMissionNotes.Checked Then OpenMissionNotes(lastRowId)

        If Not Directory.Exists(destFldr) Then
            If Not File.Exists(sourceZip) Then
                MsgBox("Source zip file not found. Can't launch fan mission.", MsgBoxStyle.Critical)
                Exit Sub
            End If
            _installing = True
            Try
                Directory.CreateDirectory(destFldr)
                Await Task.Run(Sub() UnzipMission(sourceZip, destFldr))   'only the slow part runs in the background
            Catch ex As Exception
                log("Install failed for " & sourceZip & ": " & ex.ToString)
                Try
                    If Directory.Exists(destFldr) Then Directory.Delete(destFldr, True)
                Catch
                End Try
                MsgBox("Error launching fan mission. Error was: " & ex.Message, MsgBoxStyle.Critical)
                Exit Sub
            Finally
                _installing = False
                lblSyncProg.Visible = False
                pbSyncProg.Visible = False
                btnSync.Visible = True
            End Try
        End If

        Try
            FixMissFlags(destFldr)
        Catch ex As Exception
            log("FixMissFlags failed for " & destFldr & ": " & ex.Message)   'not worth blocking the launch
        End Try
        Try
            ExcludeConflictingMods(destFldr)
        Catch ex As Exception
            log("ExcludeConflictingMods failed for " & destFldr & ": " & ex.Message)
        End Try

        Try
            MakeBakup(Path.Combine(destFldr, UserCfg))
            ApplyMaxCash(Path.Combine(destFldr, UserCfg))
            SelectedFM = installFolder      'throws if it doesn't fit the game's buffer
            ' The game loads FMs from its fm_path unless the selector hands back a different root.
            If InstallDirSetting <> "" Then FMRootPath = InstallRoot
        Catch ex As Exception
            log("Launch failed for " & installFolder & ": " & ex.ToString)
            MsgBox("Can't launch fan mission. " & ex.Message, MsgBoxStyle.Critical)
            Exit Sub
        End Try
        If FmPathMismatch Then
            log($"Warning: {GameName}'s fm_path is ""{FMRootPath}"" but missions install into ""{InstallRoot}"". If the game starts the original missions, set fm_path to the install folder (Settings > Use install folder).")
        End If
        RunAfterGameExit = cbReturnToTFMM.Checked
        FMSelReturnValue = eFMSelReturn.kSelFMRet_OK
        Close()
    End Sub

    Private UnzipDestFolder As String = ""
    ''' <summary>
    ''' NewDark games (T1/T2/SS2). When the FM ships its own gamesys (.gam) or mission (.mis) files and
    ''' a folder in the game's uber_mod_path has a file of the same name, that mod would override the
    ''' FM's copy (search order: uber_mod_path, then FM folder, then mod_path), e.g. a newer shock2.gam
    ''' replacing the 2003 one an old SS2 FM was built against. Such mod folders are excluded for this
    ''' launch via sModExcludePaths. Always sets the excludes (empty when nothing conflicts).
    ''' </summary>
    ''' <returns>The excluded uber_mod_path entries.</returns>
    Private Function ExcludeConflictingMods(fmFolder As String) As List(Of String)
        Dim excluded As New List(Of String)
        If GameVersion = "T3" Then Return excluded

        Dim fmFiles As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each pattern As String In {"*.gam", "*.mis"}
            For Each fi As FileInfo In New DirectoryInfo(fmFolder).GetFiles(pattern)
                fmFiles.Add(fi.Name)
            Next
        Next

        If fmFiles.Count > 0 AndAlso File.Exists(CamModIniPath) Then
            Dim uberLine As New Regex("^\s*uber_mod_path\s+(.+?)\s*$", RegexOptions.IgnoreCase)
            For Each line As String In File.ReadAllLines(CamModIniPath, System.Text.Encoding.Default)
                Dim m As Match = uberLine.Match(line)
                If Not m.Success Then Continue For
                For Each entry As String In m.Groups(1).Value.Split("+"c)
                    Dim modPath As String = entry.Trim
                    If modPath = "" OrElse excluded.Contains(modPath) Then Continue For
                    Dim modDir As String = Path.Combine(GamePath, modPath)
                    If Not Directory.Exists(modDir) Then Continue For
                    Dim clashes As List(Of String) = fmFiles.Where(Function(f) File.Exists(Path.Combine(modDir, f))).ToList
                    If clashes.Count > 0 Then
                        ' Excludes match the end of a mod path, so drop a leading ".\".
                        excluded.Add(If(modPath.StartsWith(".\") OrElse modPath.StartsWith("./"), modPath.Substring(2), modPath))
                        log($"Mod conflict: uber_mod_path ""{modPath}"" has {String.Join(", ", clashes)}, which would override this FM's own copy; excluding it for this mission.")
                    End If
                Next
            Next
        End If

        ModExcludePaths = String.Join("+", excluded)   'throws if it doesn't fit the game's buffer
        Return excluded
    End Function

    ''' <summary>
    ''' Thief 1/2 only. Makes sure MISSFLAG.STR can't send the player into an original-game mission:
    ''' every mission number below the FM's highest missNN.mis that the FM doesn't contain is marked
    ''' "skip" (e.g. old T1 FMs left miss_1 as "no_loadout", so New Game started Keeper's Training).
    ''' Missions the FM ships itself are never touched. The first change backs the file up as
    ''' missflag.str.tfmm.bak. Safe to run on every launch.
    ''' </summary>
    ''' <returns>Number of mission entries changed or added.</returns>
    Private Function FixMissFlags(fmFolder As String) As Integer
        If GameVersion <> "T1" AndAlso GameVersion <> "T2" Then Return 0
        Dim flagFile As String = Path.Combine(fmFolder, "strings", "missflag.str")
        If Not File.Exists(flagFile) Then Return 0

        ' Missions the FM actually contains.
        Dim misName As New Regex("^miss(\d+)\.mis$", RegexOptions.IgnoreCase)
        Dim present As New HashSet(Of Integer)
        For Each fi As FileInfo In New DirectoryInfo(fmFolder).GetFiles("*.mis")
            Dim m As Match = misName.Match(fi.Name)
            If m.Success Then present.Add(CInt(m.Groups(1).Value))
        Next
        If present.Count = 0 Then Return 0

        Dim enc As System.Text.Encoding = System.Text.Encoding.Default
        Dim lines As New List(Of String)(File.ReadAllLines(flagFile, enc))
        Dim entry As New Regex("^(\s*miss_(\d+)\s*:\s*)""([^""]*)""(.*)$", RegexOptions.IgnoreCase)
        Dim listed As New HashSet(Of Integer)
        Dim changed As New List(Of Integer)
        For i As Integer = 0 To lines.Count - 1
            Dim m As Match = entry.Match(lines(i))
            If Not m.Success Then Continue For
            Dim num As Integer = CInt(m.Groups(2).Value)
            listed.Add(num)
            Dim flags As String() = m.Groups(3).Value.Split(","c).Select(Function(f) f.Trim.ToLowerInvariant).ToArray
            If Not present.Contains(num) AndAlso Not flags.Contains("skip") Then
                lines(i) = m.Groups(1).Value & """skip""" & m.Groups(4).Value
                changed.Add(num)
            End If
        Next
        ' Original missions the file doesn't mention at all would be played too.
        For num As Integer = 1 To present.Max
            If Not present.Contains(num) AndAlso Not listed.Contains(num) Then
                lines.Add("miss_" & num & ": ""skip""")
                changed.Add(num)
            End If
        Next
        If changed.Count = 0 Then Return 0

        Dim bak As String = flagFile & ".tfmm.bak"
        If Not File.Exists(bak) Then File.Copy(flagFile, bak)
        File.WriteAllLines(flagFile, lines, enc)
        log("MISSFLAG.STR in " & fmFolder & ": marked mission(s) " & String.Join(", ", changed) & " as skip (not part of this FM)")
        Return changed.Count
    End Function

    Private Sub UnzipMission(sourceZip As String, destFldr As String)
        log("UnzipMission(""" & sourceZip & ", """ & destFldr & """")
        UnzipDestFolder = destFldr

        ToolStrip1.BeginInvoke(Sub()
                                   lblSyncProg.Text = "Preparing to install fan mission."
                                   pbSyncProg.Maximum = 100
                                   pbSyncProg.Value = 0
                                   pbSyncProg.Visible = True
                                   lblSyncProg.Visible = True
                                   btnSync.Visible = False
                               End Sub)

        ArchiveIO.ExtractToDirectory(sourceZip, destFldr, AddressOf FileExtracted)

        'If this is a "dromed only" mission (contains only .mis files), then we set it up to play normally in Thief.
        If GameVersion = "T1" Or GameVersion = "T2" Then
            If Not File.Exists(Path.Combine(destFldr, "strings", "missflag.str")) Then
                Dim newMisNum As Integer = 19
                Dim di As New DirectoryInfo(destFldr)
                For Each fi As FileInfo In di.GetFiles("*.mis")
                    newMisNum += 1
                    fi.MoveTo(Path.Combine(fi.DirectoryName, "miss" & newMisNum.ToString & ".mis"))
                Next
                If Not Directory.Exists(Path.Combine(destFldr, "strings")) Then Directory.CreateDirectory(Path.Combine(destFldr, "strings"))
                Using sw As New StreamWriter(Path.Combine(destFldr, "strings", "missflag.str"))
                    For i As Integer = 1 To 19
                        sw.WriteLine("miss_" & i.ToString & ": ""skip""")
                    Next
                    For i As Integer = 20 To newMisNum
                        sw.Write("miss_" & i.ToString & ": ""no_briefing, no_loadout")
                        sw.WriteLine(IIf(i = newMisNum, ", end""", """"))
                    Next
                    sw.Close()
                End Using
                For Each fi As FileInfo In di.GetFiles("*.str")
                    If Not Directory.Exists(Path.Combine(destFldr, "books")) Then Directory.CreateDirectory(Path.Combine(destFldr, "books"))
                    fi.MoveTo(Path.Combine(destFldr, "books", fi.Name))
                Next
            End If
        End If

        RestoreSaves(Path.ChangeExtension(sourceZip, ".saves"), destFldr)

        ToolStrip1.BeginInvoke(Sub()
                                   lblSyncProg.Visible = False
                                   pbSyncProg.Visible = False
                                   btnSync.Visible = True
                               End Sub)
    End Sub

    ''' <summary>
    ''' Restores the saves backed up by ZipSaves. Backups made since 2026-12-07 store paths relative to
    ''' the mission folder, so they go straight back into it. Older backups stored paths relative to the
    ''' folder the saves had in common, and T3's went into SaveGames, so those keep the old behaviour.
    ''' </summary>
    Private Sub RestoreSaves(savesArchive As String, destFldr As String)
        If Not File.Exists(savesArchive) Then Exit Sub
        Dim dest As String = destFldr
        If GameVersion = "T3" AndAlso Not ArchiveIO.ListFiles(savesArchive).All(Function(f) f.StartsWith("SaveGames", StringComparison.OrdinalIgnoreCase)) Then
            dest = Path.Combine(destFldr, "SaveGames")
        End If
        log("RestoreSaves: " & savesArchive & " -> " & dest)
        ArchiveIO.ExtractToDirectory(savesArchive, dest)
    End Sub

    ''' <summary>
    ''' Backs up the mission's saves to a .saves (7z) file next to its archive, with paths relative to
    ''' the mission folder.
    ''' </summary>
    Private Sub ZipSaves()
        log("ZipSaves")
        Dim fmFolder As String = Path.Combine(InstallRoot, GetGridValue(cols.InstallFolder))
        Dim lst As New List(Of String)
        If GameVersion = "SS2" Then
            For Each di As DirectoryInfo In New DirectoryInfo(fmFolder).GetDirectories("save_*")
                For Each fi As FileInfo In di.GetFiles()
                    lst.Add(fi.FullName)
                Next
            Next
        ElseIf GameVersion = "T3" Then
            Dim saveGames As String = Path.Combine(fmFolder, "SaveGames")
            If Directory.Exists(saveGames) Then        'never played: nothing to back up
                For Each fi As FileInfo In New DirectoryInfo(saveGames).GetFiles("*.*", SearchOption.AllDirectories)
                    lst.Add(fi.FullName)
                Next
            End If
        Else
            For Each fi As FileInfo In New DirectoryInfo(fmFolder).GetFiles("*.sav", SearchOption.AllDirectories)
                lst.Add(fi.FullName)
            Next
        End If
        If lst.Count > 0 Then
            Dim savfi As New FileInfo(GetGridValue(cols.FileName))
            Dim savesArchive As String = Path.Combine(GetGridValue(cols.Directory), Path.ChangeExtension(savfi.Name, ".saves"))
            log("ZipSaves: " & lst.Count & " file(s) -> " & savesArchive)
            ArchiveIO.CreateSevenZip(savesArchive, fmFolder, lst)
        End If
    End Sub

    Private Sub ApplyMaxCash(UserCfgFile As String)
        log("ApplyMaxCash(""" & UserCfgFile & """)")
        If (GameVersion = "T1" Or GameVersion = "T2") AndAlso cbMaxCash.Checked Then
            Dim UserCfgData As String = ""
            If File.Exists(UserCfgFile) Then UserCfgData = File.ReadAllText(UserCfgFile)
            UserCfgData = "cash_bonus " & If(GameVersion = "T1", "99999", "1500") & vbCrLf & UserCfgData
            File.WriteAllText(UserCfgFile, UserCfgData)
        End If
    End Sub

    Private Sub btnUninstallFanMission_Click(sender As Object, e As EventArgs) Handles btnUninstallFanMission.Click, mnuUninstallFanMission.Click, cmnuUninstallFanMission.Click
        Dim name As String = If(TypeOf sender Is ToolStripSplitButton, CType(sender, ToolStripSplitButton).Name, CType(sender, ToolStripMenuItem).Name)
        log("btnUninstallFanMission_Click (" & name & ")")
        If gridFMs.SelectedCells.Count = 0 Then Exit Sub

        Dim MissionName As String = GetGridValue(cols.MissionName)
        If MissionName = "" Then MissionName = GetGridValue(cols.FileName)
        Dim InstPath As String = Path.Combine(InstallRoot, GetGridValue(cols.InstallFolder))

        If Not Directory.Exists(InstPath) Then
            MsgBox(MissionName & " is not installed.", MsgBoxStyle.Information)
            SetMenuChoices()
            Exit Sub
        End If

        If MsgBox("Uninstall " & MissionName & "?", MsgBoxStyle.Question Or MsgBoxStyle.YesNo) <> MsgBoxResult.Yes Then Exit Sub

        Try
            ZipSaves()      'if the saves can't be backed up, don't delete anything
            Directory.Delete(InstPath, True)
            MsgBox(MissionName & " is uninstalled.", MsgBoxStyle.Information)
        Catch ex As Exception
            log("Uninstall failed for " & InstPath & ": " & ex.ToString)
            MsgBox("Could not uninstall " & MissionName & "." & vbCrLf & vbCrLf & ex.Message, MsgBoxStyle.Critical)
        End Try
        SetMenuChoices()
    End Sub

    Private Sub btnPlayOriginalMissions_Click(sender As Object, e As EventArgs) Handles btnPlayOriginalMissions.Click, mnuPlayOriginalMissions.Click, cmnuPlayOriginalMissions.Click
        Dim name As String = If(TypeOf sender Is ToolStripSplitButton, CType(sender, ToolStripSplitButton).Name, CType(sender, ToolStripMenuItem).Name)
        log("btnPlayOriginalMissions_Click (" & name & ")")
        CommitGridEdits()
        ApplyMaxCash(Path.Combine(GamePath, UserCfg))
        FMSelReturnValue = eFMSelReturn.kSelFMRet_Cancel
        Close()
    End Sub

    Private Sub btnPlayOriginalMissions_DropDownItemClicked(sender As Object, e As ToolStripItemClickedEventArgs) Handles btnPlayOriginalMissions.DropDownItemClicked, mnuPlayOriginalMissions.DropDownItemClicked, cmnuPlayOriginalMissions.DropDownItemClicked
        Dim name As String = If(TypeOf sender Is ToolStripSplitButton, CType(sender, ToolStripSplitButton).Name, CType(sender, ToolStripMenuItem).Name)
        log("btnPlayOriginalMissions_DropDownItemClick (" & name & ") : " & e.ClickedItem.Text)
        Dim MissionIndex As Integer = e.ClickedItem.Text.Substring(0, 2).Trim
        CommitGridEdits()
        ApplyMaxCash(Path.Combine(GamePath, UserCfg))
        Dim UserCfgPath As String = Path.Combine(GamePath, UserCfg)
        Dim UserCfgData As String = If(File.Exists(UserCfgPath), File.ReadAllText(UserCfgPath), "")
        UserCfgData = "starting_mission " & MissionIndex & vbCrLf & UserCfgData
        File.WriteAllText(Path.Combine(GamePath, UserCfg), UserCfgData)
        FMSelReturnValue = eFMSelReturn.kSelFMRet_Cancel
        Close()
    End Sub

    Private Sub SyncInfoEventHandler(sender As Object, e As SyncInfoEventArgs)
        If IsDisposed OrElse Not IsHandleCreated Then Exit Sub
        If e.IsComplete Then
            log("Sync complete")
            BeginInvoke(Sub()
                            pbSyncProg.Visible = False
                            lblSyncProg.Visible = False
                            btnSync.Visible = True
                            mnuRescanDetails.Enabled = True
                            mnuRereadText.Enabled = True
                            For Each kv As KeyValuePair(Of Integer, String()) In e.TextUpdates
                                For Each dr As DataRow In dtMissions.Select("rowid=" & kv.Key)
                                    If kv.Value(0) IsNot Nothing Then dr("MissionName") = kv.Value(0)
                                    If kv.Value(1) IsNot Nothing Then dr("Author") = kv.Value(1)
                                Next
                            Next
                            For Each kv As KeyValuePair(Of Integer, FileInfo) In e.MovedFiles
                                For Each dr As DataRow In dtMissions.Select("rowid=" & kv.Key)
                                    dr("Filename") = kv.Value.Name
                                    dr("Directory") = kv.Value.DirectoryName
                                    dr("FileSize") = kv.Value.Length
                                Next
                            Next
                            For Each kv As KeyValuePair(Of Integer, BoycoT.TFMM.MissionDetails) In e.Details
                                For Each dr As DataRow In dtMissions.Select("rowid=" & kv.Key)
                                    dr("NewDark") = If(kv.Value.NewDark, 1, 0)
                                    dr("Scripts") = kv.Value.Scripts
                                Next
                            Next
                            For Each rowid As Integer In e.RemovedRowIds
                                For Each dr As DataRow In dtMissions.Select("rowid=" & rowid)
                                    dr.Delete()
                                Next
                            Next
                            dtMissions.AcceptChanges()
                            UpdateCounts()
                            ' Remove first so the save handler can never end up attached twice.
                            RemoveHandler dtMissions.RowChanged, AddressOf dtMissions_RowChanged
                            AddHandler dtMissions.RowChanged, AddressOf dtMissions_RowChanged
                            If e.ShowSummary AndAlso e.Summary <> "" Then MsgBox(e.Summary & ".", MsgBoxStyle.Information)
                        End Sub)
        Else
            BeginInvoke(Sub()
                            btnSync.Visible = False
                            pbSyncProg.Visible = True
                            pbSyncProg.Maximum = Math.Max(e.FileCount, 1)
                            pbSyncProg.Value = Math.Min(e.Index + 1, pbSyncProg.Maximum)
                            lblSyncProg.Visible = True
                            lblSyncProg.Text = "(" & (e.Index + 1) & " of " & e.FileCount & ", " & SyncElapsed.ToString("h\:mm\:ss") & ") " & e.Filename
                            AddDataRow(e.mi)    'no-op when e.mi is empty
                        End Sub)
        End If
    End Sub

    Private Sub AddDataRow(mi As BoycoT.TFMM.MissionInfo)
        If mi.ArchiveFile Is Nothing Then
            Exit Sub
        End If
        Debug.WriteLine(mi.ArchiveFile.Name)
        log("AddRowData(""" & mi.ArchiveFile.Name)
        If mi.ArchiveFile IsNot Nothing Then
            Dim dr As DataRow = dtMissions.NewRow
            dr("rowid") = mi.rowid
            dr("Ver") = mi.Game.ToString
            dr("Filename") = mi.ArchiveFile.Name
            dr("FileSize") = mi.ArchiveFile.Length
            dr("MissionName") = mi.Title
            dr("Author") = mi.Author
            dr("ReleaseDate") = mi.ReleaseDate
            dr("Rating") = 0
            dr("Completed") = "No"
            dr("FileTypes") = mi.FileTypes
            dr("Directory") = mi.ArchiveFile.DirectoryName
            dr("InstallFolder") = mi.InstallDirName
            dr("NewDark") = If(mi.NewDark, 1, 0)
            dr("Scripts") = If(mi.Scripts, "")
            dtMissions.Rows.Add(dr)
            dtMissions.AcceptChanges()
        End If
    End Sub

    Private Sub gridFMs_CellFormatting(sender As Object, e As DataGridViewCellFormattingEventArgs) Handles gridFMs.CellFormatting
        Select Case e.ColumnIndex
            Case cols.Ver
                e.Value = If(My.Resources.ResourceManager.GetObject(e.Value & vbNullString), My.Resources.err)
            Case cols.NewDark
                e.Value = If(e.Value Is Nothing OrElse IsDBNull(e.Value) OrElse CInt(e.Value) = 0, "", "Yes")
                e.FormattingApplied = True
            Case cols.FileSize
                e.Value = If(e.Value Is Nothing OrElse IsDBNull(e.Value), "", FormatFileSize(CLng(e.Value)))
            Case cols.Released
                If e.Value IsNot Nothing AndAlso Not IsDBNull(e.Value) Then
                    If IsDate(e.Value.ToString) Then
                        e.Value = CDate(e.Value).ToString("d", CultureInfo.CurrentCulture)
                    End If
                End If
        End Select
    End Sub

    Private Sub UpdateCounts()
        lblTotalMissionFiles.Text = TotalRowCount.ToString("N0", CultureInfo.CurrentCulture)
        lblTotalDisplayed.Text = FilteredRowCount.ToString("N0", CultureInfo.CurrentCulture)
    End Sub

    Dim lastRowId As Integer = -1
    Dim lastRow As Integer = -1
    Private Sub gridFMs_CellClick(sender As Object, e As DataGridViewCellEventArgs) Handles gridFMs.CellClick
        log("gridFMs_CellClick : col=" & e.ColumnIndex & ", row=" & e.RowIndex)
        If gridFMs.SelectedCells.Count > 0 AndAlso gridFMs.SelectedCells(0).RowIndex <> lastRow Then
            If UserNoteDirty Then
                Dim tp As TabPage = tabsDocs.TabPages.Item(tabsDocs.TabPages.Count - 1)
                Dim txt As TextBox = CType(tp.Controls.Item(0), TextBox)
                SaveUserNote(lastRowId, txt.Text)
                UserNoteDirty = False
            End If
            lastRow = gridFMs.SelectedCells(0).RowIndex
            lastRowId = gridFMs.Rows(lastRow).Cells(0).Value
            With CType(gridFMs.Rows.Item(gridFMs.SelectedCells(0).RowIndex), DataGridViewRow)
                Dim nv As NameValueCollection = SelectInfoFiles(CInt(.Cells(0).Value))
                UpdateInfoTabs(lastRowId, nv)
                SetMenuChoices()
            End With
        End If
    End Sub

    Private Sub SetMenuChoices()
        log("SetMenuChoices")
        With CType(gridFMs.Rows.Item(gridFMs.SelectedCells(0).RowIndex), DataGridViewRow)
            Dim GameVer As String = .Cells(cols.Ver).Value.ToString
            Dim GameIsMatch As Boolean = (GameVer = GameVersion)
            Dim GameIsInstalled As Boolean = Directory.Exists(Path.Combine(InstallRoot, .Cells(cols.InstallFolder).Value.ToString))
            mnuPlayFanMission.Visible = GameIsMatch
            cmnuPlayFanMission.Visible = GameIsMatch
            btnUninstallFanMission.Visible = GameIsInstalled
            mnuUninstallFanMission.Visible = GameIsInstalled
            cmnuUninstallFanMission.Visible = GameIsInstalled
            If GameIsInstalled Then
                Dim bmp As System.Drawing.Bitmap = GetIcon(GameVer)
                btnUninstallFanMission.Image = bmp
                mnuUninstallFanMission.Image = bmp
                cmnuUninstallFanMission.Image = bmp
            End If
        End With
    End Sub

    Private Function GetIcon(GameVer As String) As System.Drawing.Bitmap
        log("GetIcon(" & GameVer & ")")
        Select Case GameVer
            Case "SS2" : Return My.Resources.SS2
            Case "T1" : Return My.Resources.T1
            Case "T2" : Return My.Resources.T2
            Case "T3" : Return My.Resources.T3
            Case Else : Return My.Resources.err
        End Select
    End Function

    Private Sub gridFMs_CellMouseDown(sender As Object, e As DataGridViewCellMouseEventArgs) Handles gridFMs.CellMouseDown
        log("gridFMs_CellMouseDown : col=" & e.ColumnIndex & ", row=" & e.RowIndex & ", button=" & e.Button.ToString)
        If e.Button = MouseButtons.Right Then
            gridFMs.Item(e.ColumnIndex, e.RowIndex).Selected = True
            gridFMs_CellClick(Nothing, New DataGridViewCellEventArgs(e.ColumnIndex, e.RowIndex))
        End If
    End Sub

    Dim UserNoteDirty As Boolean = False
    Private Shared ReadOnly ReadmeFont As New Font("Consolas", 9.75F)

    Private Sub UpdateInfoTabs(rowid As Integer, nv As NameValueCollection)
        log("UpdateInfoTabs")
        tabsDocs.TabPages.Clear()
        For Each key As String In nv
            Dim tp As New TabPage(key)
            Select Case key.ToLower.Substring(key.LastIndexOf("."c))
                Case ".txt", ".glml"
                    ' Fixed-width font: readmes line up "Title  : ..." columns with spaces.
                    Dim t As New TextBox With {.Multiline = True, .Dock = DockStyle.Fill, .ReadOnly = True, .Parent = tp, .ScrollBars = ScrollBars.Vertical, .WordWrap = True,
                                               .Font = ReadmeFont, .Text = nv(key)}
                Case ".rtf"
                    Dim r As New RichTextBox With {.Dock = DockStyle.Fill, .ReadOnly = True, .Parent = tp, .ScrollBars = RichTextBoxScrollBars.Vertical, .WordWrap = True, .Rtf = nv(key)}
                Case ".htm", ".html"
                    Dim b As New WebBrowser With {.Dock = DockStyle.Fill, .DocumentText = nv(key), .Parent = tp}
            End Select
            tabsDocs.TabPages.Add(tp)
        Next
        Dim tpUserNotes As New TabPage("User Notes")
        Dim txtUserNotes As New TextBox With {.Multiline = True, .Dock = DockStyle.Fill, .Parent = tpUserNotes, .ScrollBars = ScrollBars.Vertical, .WordWrap = True}
        txtUserNotes.Text = GetUserNotesFromDb(rowid)
        AddHandler txtUserNotes.TextChanged, Sub() UserNoteDirty = True
        tabsDocs.TabPages.Add(tpUserNotes)
    End Sub

    Private Sub btnSync_Click(sender As Object, e As EventArgs) Handles btnSync.Click
        log("btnSync_Click")
        RemoveHandler dtMissions.RowChanged, AddressOf dtMissions_RowChanged
        btnSync.Visible = False
        mnuRescanDetails.Enabled = False
        mnuRereadText.Enabled = False
        SyncMissionFolders()
    End Sub

    Private Sub mnuRereadText_Click(sender As Object, e As EventArgs) Handles mnuRereadText.Click
        log("mnuRereadText_Click")
        If MsgBox("TFMM will look for missions whose name, author or readme has '?' in place of accented letters (e.g. ""Kr?lestwo"") and read those archives again." & vbCrLf & vbCrLf &
                  "Names and authors are only replaced if they still contain such a '?', so ones you've edited are kept. Start now?",
                  MsgBoxStyle.Question Or MsgBoxStyle.YesNo) <> MsgBoxResult.Yes Then Exit Sub
        RemoveHandler dtMissions.RowChanged, AddressOf dtMissions_RowChanged
        btnSync.Visible = False
        mnuRescanDetails.Enabled = False
        mnuRereadText.Enabled = False
        RereadMissionText()
    End Sub

    Private Sub mnuRescanDetails_Click(sender As Object, e As EventArgs) Handles mnuRescanDetails.Click
        log("mnuRescanDetails_Click")
        Dim pending As Integer = dtMissions.Select("NewDark IS NULL").Length
        Dim all As Boolean = False
        If pending = 0 Then
            ' Everything is filled in; offer a full rescan (e.g. after the .mis reading rules improved).
            If MsgBox("All missions already have NewDark/Scripts details." & vbCrLf & vbCrLf &
                      "Read the .mis files of all " & dtMissions.Rows.Count.ToString("N0", CultureInfo.CurrentCulture) &
                      " missions again? This opens every archive, so it can take a while on a large library.",
                      MsgBoxStyle.Question Or MsgBoxStyle.YesNo) <> MsgBoxResult.Yes Then Exit Sub
            all = True
        ElseIf MsgBox(pending.ToString("N0", CultureInfo.CurrentCulture) & " missions need their .mis files read. This opens each archive once, so it can take a while on a large library. Start now?",
                  MsgBoxStyle.Question Or MsgBoxStyle.YesNo) <> MsgBoxResult.Yes Then
            Exit Sub
        End If
        RemoveHandler dtMissions.RowChanged, AddressOf dtMissions_RowChanged
        btnSync.Visible = False
        mnuRescanDetails.Enabled = False
        mnuRereadText.Enabled = False
        RescanMissionDetails(all)
    End Sub

    Private Sub mnuMissions_Click(sender As Object, e As EventArgs) Handles mnuAllMissions.Click, mnuOnlyGameMissions.Click
        Dim mi As ToolStripMenuItem = CType(sender, ToolStripMenuItem)
        log("mnuMissions_Click : " & mi.Name)
        If mi.Name = "mnuAllMissions" Then
            mnuAllMissions.Checked = True
            mnuOnlyGameMissions.Checked = False
            ViewAllMissions = True
        Else
            mnuAllMissions.Checked = False
            mnuOnlyGameMissions.Checked = True
            ViewAllMissions = False
        End If
        txtFilter_TextChanged(Nothing, Nothing)
        gridFMs.Columns.Item(cols.Ver).Visible = ViewAllMissions
        SaveFMSelCfg()
    End Sub

    Private Sub ShowGameInfoToolStripMenuItem_Click(sender As Object, e As EventArgs) Handles ShowGameInfoToolStripMenuItem.Click
        log("ShowGameInfoToolStripMenuItem_Click")
        Dim gInfo As String =
        "AppPath: " & AppPath & vbCrLf &
        "GamePath: " & GamePath & vbCrLf &
        "GameVerRaw: " & GameVersionRaw & vbCrLf &
        "GameVer: " & GameVersion & vbCrLf &
        "GameName: " & GameName & vbCrLf &
        "FMRootPath: " & FMRootPath & vbCrLf &
        "Install folder: " & InstallRoot & If(InstallDirSetting = "", " (fm_path)", " (Settings)") & vbCrLf
        MsgBox(gInfo)
    End Sub

    Private Sub gridFMs_CellDoubleClick(sender As Object, e As DataGridViewCellEventArgs) Handles gridFMs.CellDoubleClick
        log("gridFMs_CellDoubleClick : col=" & e.ColumnIndex & ", row=" & e.RowIndex)
        If e.RowIndex = -1 Then Exit Sub
        Select Case e.ColumnIndex
            Case cols.Directory
                Process.Start(gridFMs.Item(cols.Directory, e.RowIndex).Value.ToString)
            Case cols.FileName
                Process.Start(Path.Combine(gridFMs.Item(cols.Directory, e.RowIndex).Value.ToString, gridFMs.Item(cols.FileName, e.RowIndex).Value.ToString))
            Case cols.InstallFolder
                Dim InstPath As String = Path.Combine(InstallRoot, GetGridValue(cols.InstallFolder))
                If Directory.Exists(InstPath) Then
                    Process.Start(InstPath)
                Else
                    MsgBox("This mission is either not installed, or it is not a " & GameName & " mission.", vbInformation)
                End If
            Case cols.Ver
                With New dlgGameVer(gridFMs.CurrentCell.Value)
                    If .ShowDialog = DialogResult.OK Then
                        Dim dr As DataRow = dtMissions.Select("rowid=" & gridFMs.Rows(gridFMs.SelectedCells(0).RowIndex).Cells(0).Value)(0)
                        dr.Item("Ver") = .SelectedValue
                    End If
                End With
        End Select
    End Sub

    Private Function GetGridValue(col As cols) As String
        Return GetSelectedGridRow.Cells(col).Value.ToString
    End Function

    Private Function GetSelectedGridRow() As DataGridViewRow
        Return CType(gridFMs.Rows.Item(gridFMs.SelectedCells(0).RowIndex), DataGridViewRow)
    End Function

    Private Sub mnuMaxCash_Click(sender As Object, e As EventArgs) Handles mnuMaxCash.Click
        log("mnuMaxCash_Click : checked=" & mnuMaxCash.Checked.ToString)
        cbMaxCash.Checked = mnuMaxCash.Checked
    End Sub
    Private Sub cbMaxCash_Click(sender As Object, e As EventArgs) Handles cbMaxCash.Click
        log("cbMaxCash_Click : checked=" & cbMaxCash.Checked.ToString)
        mnuMaxCash.Checked = cbMaxCash.Checked
    End Sub

    Private Sub mnuReturnToTFMM_Click(sender As Object, e As EventArgs) Handles mnuReturnToTFMM.Click
        log("mnuReturnToTFMM_Click : checked=" & mnuReturnToTFMM.Checked.ToString)
        cbReturnToTFMM.Checked = mnuReturnToTFMM.Checked
    End Sub

    Private Sub cbReturnToTFMM_Click(sender As Object, e As EventArgs) Handles cbReturnToTFMM.Click
        log("cbReturnToTFMM_Click : checked=" & cbReturnToTFMM.Checked.ToString)
        mnuReturnToTFMM.Checked = cbReturnToTFMM.Checked
    End Sub

    Private Sub cbOpenMissionNotes_Click(sender As Object, e As EventArgs) Handles cbOpenMissionNotes.Click
        log("cbOpenMissionNotes_Click : checked=" & cbOpenMissionNotes.Checked.ToString)
        mnuOpenMissionNotes.Checked = cbOpenMissionNotes.Checked
    End Sub

    Private Sub mnuOpenMissionNotes_Click(sender As Object, e As EventArgs) Handles mnuOpenMissionNotes.Click
        log("mnuOpenMissionNotes_Click : checked=" & mnuOpenMissionNotes.Checked.ToString)
        cbOpenMissionNotes.Checked = mnuOpenMissionNotes.Checked
    End Sub

#Region "Archive Event Handlers"

    ''' <summary>Called by ArchiveIO.ExtractToDirectory after each file of a mission is unzipped.</summary>
    Private Sub FileExtracted(relativePath As String, percentDone As Integer)
        If GameVersion <> "T3" Then    'no decoding necessary for TDS
            Dim fi As New FileInfo(Path.Combine(UnzipDestFolder, relativePath))
            Select Case fi.Extension.ToLower
                Case ".mp3", ".ogg" : If Not ConvertToWav(fi) Then log("ffmpeg could not convert " & fi.FullName)
            End Select
        End If
        ToolStrip1.BeginInvoke(Sub()
                                   pbSyncProg.Value = Math.Max(0, Math.Min(100, percentDone))
                                   lblSyncProg.Text = relativePath
                               End Sub)
    End Sub

    Private Sub gridFMs_Sorted(sender As Object, e As EventArgs) Handles gridFMs.Sorted
        SetMenuChoices()
    End Sub

#End Region

#Region "Drag & Drop"

    Private dragIndex As Integer
    Private dropIndex As Integer
    Private dragRect As Rectangle

    Private Sub gridFMs_DragOver(sender As Object, e As DragEventArgs) Handles gridFMs.DragOver
        If e.Data.GetDataPresent(GetType(DataGridViewRow)) Then
            e.Effect = DragDropEffects.Move
        Else
            e.Effect = DragDropEffects.None
        End If
    End Sub

    Private Sub gridFMs_MouseDown(sender As Object, e As MouseEventArgs) Handles gridFMs.MouseDown
        dragIndex = gridFMs.HitTest(e.X, e.Y).RowIndex
        If dragIndex > -1 Then
            Dim dragSize As Size = SystemInformation.DragSize
            dragRect = New Rectangle(New Point(e.X - (dragSize.Width / 2), e.Y - (dragSize.Height / 2)), dragSize)
        Else
            dragRect = Rectangle.Empty
        End If
    End Sub

    Private Sub gridFMs_MouseMove(sender As Object, e As MouseEventArgs) Handles gridFMs.MouseMove
        If (e.Button And MouseButtons.Left) = MouseButtons.Left Then
            If (dragRect <> Rectangle.Empty AndAlso Not dragRect.Contains(e.X, e.Y)) Then
                gridFMs.DoDragDrop(gridFMs.Rows(dragIndex), DragDropEffects.Move)
            End If
        End If
    End Sub

    Private Sub gridFMs_DragDrop(sender As Object, e As DragEventArgs) Handles gridFMs.DragDrop
        Dim p As Point = gridFMs.PointToClient(New Point(e.X, e.Y))
        dropIndex = gridFMs.HitTest(p.X, p.Y).RowIndex
        e.Effect = DragDropEffects.None
        ' Dropped on a header, empty space, or onto itself: nothing to copy.
        If dragIndex < 0 OrElse dropIndex < 0 OrElse dragIndex = dropIndex Then Exit Sub
        If MsgBox("Copy meta data from " & gridFMs.Item(cols.FileName, dragIndex).Value.ToString & " to " & gridFMs.Item(cols.FileName, dropIndex).Value.ToString & "?", MsgBoxStyle.YesNo Or MsgBoxStyle.Question) = MsgBoxResult.Yes Then
            Dim dragRow As DataRow = dtMissions.Select("rowid=" & gridFMs.Item(cols.id, dragIndex).Value)(0)
            Dim dropRow As DataRow = dtMissions.Select("rowid=" & gridFMs.Item(cols.id, dropIndex).Value)(0)
            dropRow.Item(cols.Ver) = dragRow(cols.Ver)
            dropRow.Item(cols.MissionName) = dragRow(cols.MissionName)
            dropRow.Item(cols.Author) = dragRow(cols.Author)
            dropRow.Item(cols.Rating) = dragRow(cols.Rating)
            dropRow.Item(cols.Completed) = dragRow(cols.Completed)
            dropRow.AcceptChanges()
            SaveUserNote(dropRow.Item(cols.id), GetUserNotesFromDb(dragRow.Item(cols.id)))
        End If
    End Sub

    ''' <summary>
    ''' Thread-Safe logging
    ''' </summary>
    ''' <param name="msg">The message to insert into the log file.</param>
    Private Sub log(msg As String)
        WriteLog(msg)
    End Sub

#End Region

End Class