Imports map = BoycoT.TFMM.MissionArchiveParser

Public Class SyncInfoEventArgs
    Inherits EventArgs
    Public Filename As String
    Public FileCount As Integer
    Public Index As Integer
    Public mi As map.MissionInfo
    ''' <summary>True on the single final event raised when a sync finishes (successfully or not).</summary>
    Public IsComplete As Boolean
End Class
