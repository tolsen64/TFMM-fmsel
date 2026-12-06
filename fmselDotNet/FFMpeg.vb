Imports System.IO

Module FFMpeg

    ''' <summary>
    ''' Converts an .mp3/.ogg to .wav next to it. Deletes the source only if the conversion succeeded.
    ''' </summary>
    ''' <returns>True if the .wav was created.</returns>
    Public Function ConvertToWav(inputFile As FileInfo) As Boolean
        Dim outFile As String = Path.ChangeExtension(inputFile.FullName, ".wav")
        Using p As New Process
            With p.StartInfo
                .FileName = Path.Combine(AppPath, "ffmpeg.exe")
                ' -nostdin/-y: never stop and wait for an "Overwrite? [y/N]" answer nobody can see.
                .Arguments = $"-nostdin -y -loglevel error -i ""{inputFile.FullName}"" ""{outFile}"""
                .CreateNoWindow = True
                .UseShellExecute = False
            End With
            p.Start()
            If Not p.WaitForExit(120000) Then
                Try
                    p.Kill()
                Catch
                End Try
                Return False
            End If
            If p.ExitCode = 0 AndAlso File.Exists(outFile) Then
                inputFile.Delete()
                Return True
            End If
            Return False
        End Using
    End Function

End Module
