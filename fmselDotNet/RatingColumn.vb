Imports System
Imports System.Collections.Generic
Imports System.ComponentModel
Imports System.Data
Imports System.Drawing
Imports System.Text
Imports System.Windows.Forms

Public Class RatingColumn
    Inherits DataGridViewImageColumn
    Public Sub New()
        Me.CellTemplate = New RatingCell()
        Me.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter
        Me.ValueType = GetType(Integer)
    End Sub
End Class

Public Class RatingCell
        Inherits DataGridViewImageCell
        Public Sub New()
            ' Value type is an integer. 
            ' Formatted value type is an image since we derive from the ImageCell 
            Me.ValueType = GetType(Integer)
        End Sub

        Protected Overrides Function GetFormattedValue(value As Object, rowIndex As Integer, ByRef cellStyle As DataGridViewCellStyle, valueTypeConverter As TypeConverter, formattedValueTypeConverter As TypeConverter, context As DataGridViewDataErrorContexts) As Object
            ' Convert integer to star images (gold stars for the rating, grey for the rest)
            Dim stars As Integer = 0
            If value IsNot Nothing AndAlso Not IsDBNull(value) Then Integer.TryParse(value.ToString, stars)
            Return starImages(Math.Max(0, Math.Min(5, stars)))
        End Function

        Public Overrides ReadOnly Property DefaultNewRowValue() As Object
            ' default new row to 3 stars 
            Get
                Return 3
            End Get
        End Property

        Protected Overrides Sub Paint(graphics As Graphics, clipBounds As Rectangle, cellBounds As Rectangle, rowIndex As Integer, elementState As DataGridViewElementStates, value As Object,
            formattedValue As Object, errorText As String, cellStyle As DataGridViewCellStyle, advancedBorderStyle As DataGridViewAdvancedBorderStyle, paintParts As DataGridViewPaintParts)
            Dim cellImage As Image = DirectCast(formattedValue, Image)

            Dim starNumber As Integer = GetStarFromMouse(cellBounds, Me.DataGridView.PointToClient(Control.MousePosition))

            If starNumber <> -1 Then
                cellImage = starImages(starNumber)     'preview the rating under the mouse
            End If

            ' surpress painting of selection 
            MyBase.Paint(graphics, clipBounds, cellBounds, rowIndex, elementState, value,
                cellImage, errorText, cellStyle, advancedBorderStyle, (paintParts And Not DataGridViewPaintParts.SelectionBackground))
        End Sub

        ' Update cell's value when the user clicks on a star 
        Protected Overrides Sub OnContentClick(e As DataGridViewCellEventArgs)
            MyBase.OnContentClick(e)
            Dim starNumber As Integer = GetStarFromMouse(Me.DataGridView.GetCellDisplayRectangle(Me.DataGridView.CurrentCellAddress.X, Me.DataGridView.CurrentCellAddress.Y, False), Me.DataGridView.PointToClient(Control.MousePosition))

            If starNumber <> -1 Then
                Me.Value = starNumber
                ' Commit the row now, so the rating is saved straight away (see frmMain.CommitGridEdits).
                Dim drv As DataRowView = TryCast(Me.OwningRow?.DataBoundItem, DataRowView)
                If drv IsNot Nothing Then drv.EndEdit()
            End If
        End Sub

#Region "Invalidate cells when mouse moves or leaves the cell"
        Protected Overrides Sub OnMouseLeave(rowIndex As Integer)
            MyBase.OnMouseLeave(rowIndex)
            Me.DataGridView.InvalidateCell(Me)
        End Sub
        Protected Overrides Sub OnMouseMove(e As DataGridViewCellMouseEventArgs)
            MyBase.OnMouseMove(e)
            Me.DataGridView.InvalidateCell(Me)
        End Sub
#End Region

#Region "Private Implementation"
        Shared starImages As Image()
        Const IMAGEWIDTH As Integer = 58

        Private Function GetStarFromMouse(cellBounds As Rectangle, mouseLocation As Point) As Integer
            If cellBounds.Contains(mouseLocation) Then

                Dim mouseXRelativeToCell As Integer = (mouseLocation.X - cellBounds.X)
                Dim imageXArea As Integer = (cellBounds.Width / 2) - (IMAGEWIDTH \ 2)
                If ((mouseXRelativeToCell + 4) < imageXArea) OrElse (mouseXRelativeToCell >= (imageXArea + IMAGEWIDTH)) Then
                    Return -1
                Else
                    Dim oo As Integer = CInt(Math.Truncate(Math.Round(((CSng(mouseXRelativeToCell - imageXArea + 5) / CSng(IMAGEWIDTH)) * 5.0F), MidpointRounding.AwayFromZero)))
                    Return Math.Max(0, Math.Min(5, oo))    'clamp instead of breaking into the debugger
                End If
            Else
                Return -1
            End If
        End Function
        ' setup star images 
#Region "Load star images"
        Shared Sub New()
            ' Gold stars (starhot0 is all grey, so it also serves for "not rated").
            starImages = New Image() {My.Resources.starhot0, My.Resources.starhot1, My.Resources.starhot2,
                                      My.Resources.starhot3, My.Resources.starhot4, My.Resources.starhot5}
        End Sub
#End Region

#End Region

    End Class
