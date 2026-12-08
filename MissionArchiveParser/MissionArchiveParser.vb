Imports System.IO
Imports System.Text
Imports System.Text.Encoding
Imports System.Text.RegularExpressions
Imports System.Security.Cryptography

Public Module MissionArchiveParser

    Public Enum Game
        Unk = 0
        T1 = 1
        T2 = 2
        T3 = 3
        SS2 = 10
        DM = 11
    End Enum

    Public Structure InfoFile
        Public Filename As String
        Public FileContent As String
    End Structure

    Public Structure MissionInfo
        Public rowid As Integer 'To be added later by caller.
        Public ArchiveFile As FileInfo
        Public MD5 As String
        Public Game As Game
        Public ReleaseDate As Date
        Public Title As String
        Public Author As String
        Public InstallDirName As String
        Public InfoFiles As List(Of InfoFile)
        Public FileTypes As String
        ''' <summary>Set when parsing failed (ArchiveFile is then Nothing).</summary>
        Public ErrorMessage As String
        ''' <summary>True if any .mis was built with NewDark (has a WREXT chunk).</summary>
        Public NewDark As Boolean
        ''' <summary>Non-standard script modules the missions load, e.g. "nvscript, tnhscript". Empty if none.</summary>
        Public Scripts As String
    End Structure

    ''' <summary>
    ''' What the .mis files in an archive say about the mission. See claude/mis-file-format.md.
    ''' </summary>
    Public Class MissionDetails
        Public Game As Game = Game.Unk
        Public NewDark As Boolean
        Public Scripts As String = ""
        ''' <summary>Number of .mis files found in the archive.</summary>
        Public MisCount As Integer
        Public ErrorMessage As String
    End Class

    Public Function ParseMissionArchive(ByVal FileName As String) As MissionInfo
        Debug.WriteLine("ParseMissionArchive(" & FileName & ")")
        Try
            Dim mi As New MissionInfo With {.ArchiveFile = New FileInfo(FileName),
                                        .MD5 = GetMD5(FileName),
                                        .Game = Game.Unk,
                                        .ReleaseDate = New Date(1998, 11, 30),
                                        .InfoFiles = New List(Of InfoFile)
                                       }
            Dim titlesStr As String = ""
            Dim darkmodTxt As String = ""
            Dim alMisNums As New ArrayList
            Dim misDetails As New MissionDetails
            Dim misScripts As New SortedSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Dim fileTypes As New List(Of String)

            mi.InstallDirName = New Regex("[^a-z0-9]", RegexOptions.IgnoreCase).Replace(Path.GetFileNameWithoutExtension(mi.ArchiveFile.Name), "")
            If mi.InstallDirName.Length > 30 Then mi.InstallDirName = mi.InstallDirName.Substring(0, 30)

            ' One pass through the archive; see ArchiveIO for why.
            For Each entry As ArchiveFile In ArchiveIO.GetFiles(FileName)
                If entry.IsDirectory Then Continue For

                If entry.LastWriteTime.HasValue Then
                    Dim d As Date = entry.LastWriteTime.Value.Date
                    If d > mi.ReleaseDate.Date AndAlso d < Now.Date Then mi.ReleaseDate = d
                End If
                Dim fName As String = entry.FileName
                Dim ext As String = entry.Extension
                If Not fileTypes.Contains(ext) Then fileTypes.Add(ext)
                Select Case fName.ToLower
                    Case "titles.str", "title.str"
                        titlesStr = GetEntryText(entry)
                    Case "darkmod.txt"
                        mi.Game = Game.DM
                        With New StringReader(GetEntryText(entry))
                            Do While .Peek <> -1
                                darkmodTxt = .ReadLine & vbNullString
                                If darkmodTxt.ToLower.StartsWith("title:") Then
                                    mi.Title = darkmodTxt.Substring(darkmodTxt.IndexOf(":") + 1).Trim
                                ElseIf darkmodTxt.ToLower.StartsWith("author:") Then
                                    mi.Author = darkmodTxt.Substring(darkmodTxt.IndexOf(":") + 1).Trim
                                End If
                                If mi.Title <> "" AndAlso mi.Author <> "" Then Exit Do
                            Loop
                        End With
                End Select

                If ext <> "" Then
                    Select Case ext.ToUpper
                        Case ".MIS"
                            alMisNums.Add(GetNums(fName)) 'To be used to get title from titles.str if necessary
                            AddMisFile(entry, misDetails, misScripts)
                        Case ".IBT", ".CBT"
                            mi.Game = Game.T3
                        Case ".RTF", ".HTM", ".HTML", ".TXT"
                            Dim info As New InfoFile With {.Filename = fName, .FileContent = GetEntryText(entry)}
                            mi.InfoFiles.Add(info)
                        Case ".GLML"
                            Dim glml As String = GetEntryText(entry)
                            With New Regex("(\[GL|\[/GL).*?\]") 'Matches all [GL..] and [/GL..] tags
                                Do Until Not .IsMatch(glml)
                                    glml = .Replace(glml, "")
                                Loop
                            End With
                            Dim info As New InfoFile With {.Filename = fName, .FileContent = glml}
                            mi.InfoFiles.Add(info)
                    End Select
                End If

            Next

            ' Game from the first readable .mis, unless darkmod.txt / .ibt / .cbt already decided it.
            If mi.Game = Game.Unk Then mi.Game = misDetails.Game
            mi.NewDark = misDetails.NewDark
            mi.Scripts = String.Join(", ", misScripts)

            fileTypes.Sort()
            mi.FileTypes = Join(fileTypes.ToArray, "").Replace(".", " ").Trim

            'This will search all the found text files for Author & Title
            Dim rxTitleAuthor As New Regex("^\s*?(mission|level|)\s*?(?<param>name|title|author)(s|)\s*?:\s*?(?<value>.*?)\s*?$", RegexOptions.ExplicitCapture + RegexOptions.IgnoreCase + RegexOptions.Multiline)

            mi.Title &= vbNullString
            mi.Author &= vbNullString

            If mi.Author = "" Or mi.Title = "" Then
                For Each info As InfoFile In mi.InfoFiles
                    Dim str As String = info.FileContent
                    If info.Filename.ToLower.EndsWith(".rtf") AndAlso str.StartsWith("{\rtf1\") Then
                        str = Rtf2Txt(str)
                    End If

                    For Each m As Match In rxTitleAuthor.Matches(str)
                        Select Case m.Groups("param").Value.ToLower
                            Case "title" : If mi.Title = "" Then mi.Title = m.Groups("value").Value.Replace("""", "")
                            Case "author" : If mi.Author = "" Then mi.Author = m.Groups("value").Value.Replace("""", "")
                        End Select
                    Next
                    If mi.Title <> "" AndAlso mi.Author <> "" Then Exit For
                Next
            End If

            ' Lowest mission number first, compared as numbers ("20" before "100"), not as text.
            Dim misNums As List(Of String) = alMisNums.Cast(Of String).Where(Function(n) n <> "").OrderBy(Function(n) n.TrimStart("0"c).Length).ThenBy(Function(n) n.TrimStart("0"c)).ToList

            If mi.Title = "" AndAlso titlesStr <> "" AndAlso misNums.Count > 0 Then   'Didn't get title from text files, get it from titles.str if it exists.
                With New Regex("(title|short)_" & misNums(0) & ":\s*?""(.+?)""", RegexOptions.Multiline + RegexOptions.IgnoreCase)
                    If .IsMatch(titlesStr) Then
                        mi.Title = .Match(titlesStr).Groups(2).Value
                    End If
                End With
            End If

            mi.Title = mi.Title.Trim
            mi.Author = mi.Author.Trim

            Return mi
        Catch ex As Exception
            ' No MsgBox here: this runs on a background thread during Sync. Callers check ArchiveFile/ErrorMessage.
            Return New MissionInfo With {.ErrorMessage = ex.ToString}
        End Try
    End Function

    ''' <summary>
    ''' Reads only the .mis files of an archive (no readmes, no MD5). Used to fill in NewDark/Scripts
    ''' for missions that were synced before TFMM knew about them.
    ''' </summary>
    Public Function ScanMissionDetails(FileName As String) As MissionDetails
        Dim details As New MissionDetails
        Dim scripts As New SortedSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Try
            For Each entry As ArchiveFile In ArchiveIO.GetFiles(FileName)
                If Not entry.IsDirectory AndAlso entry.Extension = ".mis" Then AddMisFile(entry, details, scripts)
            Next
            details.Scripts = String.Join(", ", scripts)
        Catch ex As Exception
            details.ErrorMessage = ex.ToString
        End Try
        Return details
    End Function

    ''' <summary>
    ''' Extracts one .mis and folds what it says into details (game from the first valid file;
    ''' NewDark if any file has it; scripts from all files).
    ''' </summary>
    Private Sub AddMisFile(entry As ArchiveFile, details As MissionDetails, scripts As SortedSet(Of String))
        details.MisCount += 1
        If entry.Size > Integer.MaxValue Then Exit Sub
        Dim misBuf As Byte() = entry.ReadAllBytes
        If misBuf.Length = 0 Then Exit Sub
        Dim a As MisAnalysis = AnalyzeMis(misBuf)
        If Not a.IsValid Then Exit Sub
        If details.Game = Game.Unk Then details.Game = a.Game
        If a.NewDark Then details.NewDark = True
        For Each s As String In a.Scripts
            scripts.Add(s)
        Next
    End Sub

    ''' <summary>What a single .mis file says about itself.</summary>
    Public Class MisAnalysis
        Public IsValid As Boolean
        Public Game As Game = Game.Unk
        Public NewDark As Boolean
        Public Scripts As New List(Of String)
    End Class

    ' Script modules every mission of that game loads; anything else is a custom script the FM needs.
    Private ReadOnly StandardScripts As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"convict", "gen", "allobjs"}
    Private ReadOnly ValidModuleName As New Regex("^[A-Za-z0-9_.\-]{2,}$")
    Private ReadOnly MissionModuleName As New Regex("^miss\d+$", RegexOptions.IgnoreCase)

    ''' <summary>
    ''' True for script modules the player may need to have: not the standard game modules, not the
    ''' per-mission modules of the original campaigns (miss01, miss16...), and not stray file names
    ''' (e.g. a .gam) that sometimes end up in a slot.
    ''' </summary>
    Private Function IsCustomScript(name As String) As Boolean
        Return Not StandardScripts.Contains(name) AndAlso Not MissionModuleName.IsMatch(name) AndAlso Not name.Contains(".")
    End Function

    ''' <summary>
    ''' Analyses a .mis (Dark Engine "tag file"). See claude/mis-file-format.md.
    '''   MAPPARAM chunk -> SS2.
    '''   Thief 1 vs 2 from the gamesys archetypes listed in OBJ_MAP (Mechanist/Turret/Pagan -> T2,
    '''   else Burrick/Crayman -> T1), else FOG -> T2, else DARKMISS -> T1. FOG alone isn't enough:
    '''   missions saved with NewDark have FOGZONEVAR instead, in T1 and T2 alike.
    '''   WREXT chunk -> built with NewDark.
    ''' Falls back to the original byte-pattern rules if the table of contents can't be read.
    ''' </summary>
    Public Function AnalyzeMis(data As Byte()) As MisAnalysis
        Dim result As New MisAnalysis
        Dim chunks As Dictionary(Of String, KeyValuePair(Of Integer, Integer)) = ReadTagFileToc(data)
        If chunks IsNot Nothing Then
            result.IsValid = True
            Dim thief As Game = ThiefGameFromArchetypes(data, chunks)
            If chunks.ContainsKey("MAPPARAM") Then
                result.Game = Game.SS2
            ElseIf thief <> Game.Unk Then
                result.Game = thief
            ElseIf chunks.ContainsKey("FOG") Then
                result.Game = Game.T2
            ElseIf chunks.ContainsKey("DARKMISS") Then
                result.Game = Game.T1
            End If
            result.NewDark = chunks.ContainsKey("WREXT")
            Dim scr As KeyValuePair(Of Integer, Integer)
            If chunks.TryGetValue("ScrModules", scr) Then
                For Each name As String In ReadScriptModules(data, scr.Key, scr.Value)
                    If IsCustomScript(name) AndAlso Not result.Scripts.Contains(name) Then result.Scripts.Add(name)
                Next
            End If
            If result.Game <> Game.Unk Then Return result
        End If

        ' Original rules (byte patterns anywhere in the file).
        If PatternExists(data, New Byte() {&HDE, &HAD, &HBE, &HEF}) Then
            result.IsValid = True
            If PatternExists(data, ASCII.GetBytes("HIT_EXPLOSION")) Then
                result.Game = Game.T2
            ElseIf PatternExists(data, ASCII.GetBytes("Electro Shock")) Then
                result.Game = Game.SS2
            Else
                result.Game = Game.T1
            End If
        End If
        Return result
    End Function

    ''' <summary>
    ''' T1 or T2 from the archetypes (negative ids) in OBJ_MAP, which come from the gamesys: only Thief 1's
    ''' has burricks and craymen, only Thief 2's has mechanists, turrets and pagans. Thief 2 wins when both
    ''' appear: many T2 missions ship a custom gamesys that adds T1 creatures (Aurumpendo, Defamation,
    ''' Rust Belt...), while T1 missions don't add T2's. Unk if OBJ_MAP is missing or has neither.
    ''' OBJ_MAP entries: int32 id, uint32 length, name (length bytes, NUL-terminated).
    ''' </summary>
    Private Function ThiefGameFromArchetypes(data As Byte(), chunks As Dictionary(Of String, KeyValuePair(Of Integer, Integer))) As Game
        Dim objMap As KeyValuePair(Of Integer, Integer)
        If Not chunks.TryGetValue("OBJ_MAP", objMap) Then Return Game.Unk
        Dim t1 As Boolean = False
        Dim t2 As Boolean = False
        Dim p As Long = objMap.Key
        Dim endP As Long = CLng(objMap.Key) + objMap.Value
        While p + 8 <= endP
            Dim id As Integer = BitConverter.ToInt32(data, CInt(p))
            Dim len As Long = BitConverter.ToUInt32(data, CInt(p) + 4)
            If len > endP - p - 8 Then Exit While
            If id < 0 Then
                Select Case ReadCString(data, CInt(p) + 8, CInt(len)).ToLowerInvariant
                    Case "burrick", "crayman" : t1 = True
                    Case "mechanist", "turret", "pagan" : t2 = True
                End Select
            End If
            p += 8 + len
        End While
        If t2 Then Return Game.T2
        If t1 Then Return Game.T1
        Return Game.Unk
    End Function

    ''' <summary>
    ''' Reads the table of contents of a tag file: name -> (data offset, data size).
    ''' Header: uint32 TOC offset at 0, DE AD BE EF at 0x10C, chunks from 0x110.
    ''' TOC: uint32 count, then 20-byte entries {name[12], uint32 chunk offset, uint32 data size};
    ''' each chunk has a 24-byte header before its data. Returns Nothing if anything doesn't add up.
    ''' </summary>
    Private Function ReadTagFileToc(data As Byte()) As Dictionary(Of String, KeyValuePair(Of Integer, Integer))
        If data Is Nothing OrElse data.Length < &H114 Then Return Nothing
        Dim tocOffset As Long = BitConverter.ToUInt32(data, 0)
        If tocOffset < &H110 OrElse tocOffset + 4 > data.Length Then Return Nothing
        Dim count As Long = BitConverter.ToUInt32(data, CInt(tocOffset))
        If tocOffset + 4 + count * 20 > data.Length Then Return Nothing

        Dim chunks As New Dictionary(Of String, KeyValuePair(Of Integer, Integer))(StringComparer.Ordinal)
        For i As Long = 0 To count - 1
            Dim p As Integer = CInt(tocOffset + 4 + i * 20)
            Dim name As String = ReadCString(data, p, 12)
            Dim chunkOffset As Long = BitConverter.ToUInt32(data, p + 12)
            Dim size As Long = BitConverter.ToUInt32(data, p + 16)
            If chunkOffset + 24 + size > data.Length Then Return Nothing
            If name <> "" AndAlso Not chunks.ContainsKey(name) Then
                chunks.Add(name, New KeyValuePair(Of Integer, Integer)(CInt(chunkOffset + 24), CInt(size)))
            End If
        Next
        Return chunks
    End Function

    ''' <summary>
    ''' ScrModules holds one 128-byte slot per module: a NUL-terminated name, then leftover memory.
    ''' Some slots are pure garbage, so only names that look like file names are kept.
    ''' Returned lower-case without ".osm".
    ''' </summary>
    Private Function ReadScriptModules(data As Byte(), offset As Integer, size As Integer) As List(Of String)
        Dim names As New List(Of String)
        Dim slot As Integer = If(size Mod 128 = 0, 128, 1)
        Dim p As Integer = offset
        While p < offset + size
            Dim name As String = ReadCString(data, p, Math.Min(If(slot = 1, size, slot), offset + size - p))
            If slot = 1 Then
                p += name.Length + 1
            Else
                p += slot
            End If
            If name.EndsWith(".osm", StringComparison.OrdinalIgnoreCase) Then name = name.Substring(0, name.Length - 4)
            If ValidModuleName.IsMatch(name) Then names.Add(name.ToLowerInvariant)
        End While
        Return names
    End Function

    Private Function ReadCString(data As Byte(), start As Integer, maxLen As Integer) As String
        Dim len As Integer = 0
        While len < maxLen AndAlso start + len < data.Length AndAlso data(start + len) <> 0
            len += 1
        End While
        Return Encoding.ASCII.GetString(data, start, len)
    End Function

    Private Function GetNums(ByVal strIn As String) As String
        Dim sb As New System.Text.StringBuilder(strIn)
        For Each c As Char In strIn
            If Not Char.IsDigit(c) Then
                sb.Replace(c, "")
            End If
        Next
        Return sb.ToString
    End Function

    Private Function Rtf2Txt(ByVal strIn As String) As String
        Try
            If strIn.Contains("Schneesturm") Then Return "" 'this file locks up the RichTextBox.  Only file that does it.
            Dim rtb As New Windows.Forms.RichTextBox With {.Rtf = strIn}
            Return rtb.Text
        Catch ex As Exception
            Return ""
        End Try
    End Function

    ''' <summary>
    ''' Turns a readme's bytes into text. Old readmes have no encoding marker and were written in the
    ''' Windows code page (e.g. "Królestwo" = 0xF3), newer ones are often UTF-8. Reading everything as
    ''' ASCII turned every accented letter into "?".
    '''   UTF-8 / UTF-16 byte-order mark -> that encoding
    '''   valid UTF-8 -> UTF-8
    '''   otherwise   -> DOS code page 850 if it looks like DOS text (see LooksLikeOemText), else the
    '''                  Windows (ANSI) code page
    ''' </summary>
    Friend Function DecodeText(bytes As Byte()) As String
        If bytes Is Nothing OrElse bytes.Length = 0 Then Return ""
        If bytes.Length >= 3 AndAlso bytes(0) = &HEF AndAlso bytes(1) = &HBB AndAlso bytes(2) = &HBF Then Return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3)
        If bytes.Length >= 2 AndAlso bytes(0) = &HFF AndAlso bytes(1) = &HFE Then Return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2)
        If bytes.Length >= 2 AndAlso bytes(0) = &HFE AndAlso bytes(1) = &HFF Then Return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2)
        Try
            Return New UTF8Encoding(False, True).GetString(bytes)     'throws on anything that isn't valid UTF-8
        Catch ex As DecoderFallbackException
            If LooksLikeOemText(bytes) Then Return Encoding.GetEncoding(850).GetString(bytes)
            Return Encoding.Default.GetString(bytes)
        End Try
    End Function

    ''' <summary>
    ''' True if 8-bit text looks like it was written in the DOS (OEM) code page rather than the Windows one.
    ''' In DOS text, common accented letters (ü ö ä é, Ä Ö Ü...) are bytes 0x80-0x9F, which in Windows text
    ''' are punctuation; in Windows text the same letters are 0xC0-0xFF. So count such bytes that sit between
    ''' two ASCII letters, i.e. inside a word. 0x92 is skipped: it's the Windows curly apostrophe (don’t).
    ''' </summary>
    Private Function LooksLikeOemText(bytes As Byte()) As Boolean
        Dim isLetter As Func(Of Byte, Boolean) = Function(b As Byte) (b >= &H41 AndAlso b <= &H5A) OrElse (b >= &H61 AndAlso b <= &H7A)
        Dim oem As Integer = 0
        Dim win As Integer = 0
        For i As Integer = 1 To bytes.Length - 2
            If isLetter(bytes(i - 1)) AndAlso isLetter(bytes(i + 1)) Then
                Dim b As Byte = bytes(i)
                If b >= &H80 AndAlso b <= &H9F AndAlso b <> &H92 Then
                    oem += 1
                ElseIf b >= &HC0 Then
                    win += 1
                End If
            End If
        Next
        Return oem > win
    End Function

    Private Function GetEntryText(entry As ArchiveFile) As String
        Try
            Return DecodeText(entry.ReadAllBytes).Replace(Chr(0), "").Trim
        Catch ex As Exception
            Return ex.Message
        End Try
    End Function

    Private Function PatternExists(searchIn As Byte(), searchBytes As Byte(), Optional start As Integer = 0) As Boolean
        Dim found As Integer = -1
        'only look at this if we have a populated search array and search bytes with a sensible start
        If searchIn.Length > 0 AndAlso searchBytes.Length > 0 AndAlso start <= (searchIn.Length - searchBytes.Length) AndAlso searchIn.Length >= searchBytes.Length Then
            'iterate through the array to be searched
            For i As Integer = start To searchIn.Length - searchBytes.Length
                'if the start bytes match we will start comparing all other bytes
                If searchIn(i) = searchBytes(0) Then
                    If searchIn.Length > 1 Then
                        'multiple bytes to be searched we have to compare byte by byte
                        Dim matched As Boolean = True
                        For y As Integer = 1 To searchBytes.Length - 1
                            If searchIn(i + y) <> searchBytes(y) Then
                                matched = False
                                Exit For
                            End If
                        Next
                        'everything matched up
                        If matched Then
                            found = i
                            Exit For
                        End If
                    Else
                        'search byte is only one bit nothing else to do
                        found = i
                        'stop the loop
                        Exit For
                    End If
                End If
            Next
        End If
        Return found > -1
    End Function

    Function GetMD5(ByVal filePath As String)
        Dim md5 As New MD5CryptoServiceProvider
        Using f As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 8192)
            md5.ComputeHash(f)
            f.Close()
        End Using

        Dim sb As New StringBuilder

        For Each hashByte As Byte In md5.Hash
            sb.Append(String.Format("{0:X2}", hashByte))
        Next

        Return sb.ToString
    End Function

End Module
