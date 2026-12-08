Imports System.IO
Imports SevenZip

''' <summary>
''' Reading and writing archives (zip, 7z, rar) for TFMM, via Squid-Box.SevenZipSharp and the native
''' 7z.dll next to it (SevenZipSharp loads 7z.dll from its own folder; the game is 32-bit, so this
''' must be the 32-bit 7z.dll).
''' </summary>
Public Module ArchiveIO

    ''' <summary>
    ''' One entry of an archive, as returned by GetFiles. Its contents can only be read during
    ''' that step of the For Each loop.
    ''' </summary>
    Public NotInheritable Class ArchiveFile
        Private ReadOnly _extract As Action(Of Stream)
        Private _bytes As Byte()

        Friend Sub New(info As ArchiveFileInfo, extract As Action(Of Stream), archiveTotalSize As Long)
            RelativePath = NormalizePath(info.FileName)
            FileName = RelativePath.Substring(RelativePath.LastIndexOf("\"c) + 1)
            IsDirectory = info.IsDirectory
            Size = CLng(Math.Min(info.Size, CULng(Long.MaxValue)))
            If info.LastWriteTime > Date.MinValue Then LastWriteTime = info.LastWriteTime
            Me.ArchiveTotalSize = archiveTotalSize
            _extract = extract
        End Sub

        ''' <summary>Path inside the archive, with "\" separators and no leading "\".</summary>
        Public ReadOnly Property RelativePath As String
        ''' <summary>The last part of RelativePath.</summary>
        Public ReadOnly Property FileName As String
        Public ReadOnly Property IsDirectory As Boolean
        ''' <summary>Uncompressed size in bytes.</summary>
        Public ReadOnly Property Size As Long
        Public ReadOnly Property LastWriteTime As Date?
        ''' <summary>Uncompressed size of the whole archive, for progress reporting.</summary>
        Public ReadOnly Property ArchiveTotalSize As Long

        ''' <summary>Extension including the dot, lower case; "" if there is none.</summary>
        Public ReadOnly Property Extension As String
            Get
                Dim dot As Integer = FileName.LastIndexOf("."c)
                Return If(dot < 0, "", FileName.Substring(dot).ToLowerInvariant)
            End Get
        End Property

        ''' <summary>Writes the contents to destination.</summary>
        Public Sub CopyTo(destination As Stream)
            If _bytes IsNot Nothing Then
                destination.Write(_bytes, 0, _bytes.Length)
            Else
                _extract(destination)
            End If
        End Sub

        ''' <summary>The contents, read on first use and kept for later calls.</summary>
        Public Function ReadAllBytes() As Byte()
            If _bytes Is Nothing Then
                Using ms As New MemoryStream(CInt(Math.Max(0, Math.Min(Size, 64L * 1024 * 1024))))
                    _extract(ms)
                    _bytes = ms.ToArray
                End Using
            End If
            Return _bytes
        End Function
    End Class

    ''' <summary>
    ''' Every entry of the archive (directories included, see IsDirectory), in archive order.
    ''' Only the entries whose contents are read get decompressed.
    ''' </summary>
    Public Iterator Function GetFiles(archivePath As String) As IEnumerable(Of ArchiveFile)
        Using zs As New SevenZipExtractor(archivePath)
            Dim total As Long = 0
            For Each info As ArchiveFileInfo In zs.ArchiveFileData
                total += CLng(Math.Min(info.Size, CULng(Long.MaxValue)))
            Next
            For Each info As ArchiveFileInfo In zs.ArchiveFileData
                Dim index As Integer = info.Index
                Yield New ArchiveFile(info, Sub(dest As Stream) zs.ExtractFile(index, dest), total)
            Next
        End Using
    End Function

    ''' <summary>Paths of the files (not directories) in the archive, read from its directory only.</summary>
    Public Function ListFiles(archivePath As String) As List(Of String)
        Dim result As New List(Of String)
        Using zs As New SevenZipExtractor(archivePath)
            For Each info As ArchiveFileInfo In zs.ArchiveFileData
                If Not info.IsDirectory Then result.Add(NormalizePath(info.FileName))
            Next
        End Using
        Return result
    End Function

    ''' <summary>
    ''' Extracts the whole archive into destinationFolder, overwriting existing files. SevenZipSharp
    ''' (1.6.3+) skips entries that would land outside the folder ("..\..\x" or rooted paths).
    ''' fileDone is called after each file with its relative path and the percentage done.
    ''' </summary>
    Public Sub ExtractToDirectory(archivePath As String, destinationFolder As String,
                                  Optional fileDone As Action(Of String, Integer) = Nothing)
        Directory.CreateDirectory(destinationFolder)
        Using zs As New SevenZipExtractor(archivePath)
            ' Raise the events on this thread, so fileDone runs before the next file is extracted.
            zs.EventSynchronization = EventSynchronizationStrategy.AlwaysSynchronous
            If fileDone IsNot Nothing Then
                AddHandler zs.FileExtractionFinished,
                    Sub(sender As Object, e As FileInfoEventArgs)
                        If Not e.FileInfo.IsDirectory Then fileDone(NormalizePath(e.FileInfo.FileName), e.PercentDone)
                    End Sub
            End If
            zs.ExtractArchive(destinationFolder)
        End Using
    End Sub

    ''' <summary>
    ''' Writes files into a new 7z archive, storing each path relative to baseFolder.
    ''' The archive is built under a temporary name and only replaces archivePath once complete.
    ''' </summary>
    Public Sub CreateSevenZip(archivePath As String, baseFolder As String, files As IEnumerable(Of String))
        Dim root As String = Path.GetFullPath(baseFolder).TrimEnd("\"c) & "\"
        Dim entries As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)  'entry name -> file
        For Each f As String In files
            Dim full As String = Path.GetFullPath(f)
            Dim rel As String = If(full.StartsWith(root, StringComparison.OrdinalIgnoreCase),
                                   full.Substring(root.Length), Path.GetFileName(full))
            entries(rel) = full
        Next

        Dim tmp As String = archivePath & ".tmp"
        Try
            If File.Exists(tmp) Then File.Delete(tmp)
            Dim c As New SevenZipCompressor With {.ArchiveFormat = OutArchiveFormat.SevenZip,
                                                  .CompressionMode = CompressionMode.Create,
                                                  .EventSynchronization = EventSynchronizationStrategy.AlwaysSynchronous}
            c.CompressFileDictionary(entries, tmp)
            If File.Exists(archivePath) Then File.Delete(archivePath)
            File.Move(tmp, archivePath)
        Catch
            Try
                If File.Exists(tmp) Then File.Delete(tmp)
            Catch ex As Exception
            End Try
            Throw
        End Try
    End Sub

    Private Function NormalizePath(key As String) As String
        Return If(key, "").Replace("/"c, "\"c).TrimStart("\"c).TrimEnd("\"c)
    End Function

End Module
