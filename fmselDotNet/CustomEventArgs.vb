Imports map = BoycoT.TFMM.MissionArchiveParser

Public Class SyncInfoEventArgs
    Inherits EventArgs
    Public Filename As String
    Public FileCount As Integer
    Public Index As Integer
    Public mi As map.MissionInfo
    ''' <summary>True on the single final event raised when a sync finishes (successfully or not).</summary>
    Public IsComplete As Boolean
    ''' <summary>Completion event only: rows deleted from the DB because their archive is gone.</summary>
    Public RemovedRowIds As New List(Of Integer)
    ''' <summary>Completion event only: rows whose archive was found at a new location (rowid -> new file).</summary>
    Public MovedFiles As New Dictionary(Of Integer, System.IO.FileInfo)
    ''' <summary>Completion event only: NewDark/Scripts found by "Rescan Mission Details" (rowid -> details).</summary>
    Public Details As New Dictionary(Of Integer, map.MissionDetails)
    ''' <summary>Completion event only: names/authors fixed by "Re-read Mission Text" (rowid -> {name, author}; Nothing = unchanged).</summary>
    Public TextUpdates As New Dictionary(Of Integer, String())
    ''' <summary>Completion event only: how long it took and how many archives were opened.</summary>
    Public Summary As String = ""
    ''' <summary>Completion event only: show Summary to the user (Rescan / Re-read, not the routine Sync).</summary>
    Public ShowSummary As Boolean
End Class
