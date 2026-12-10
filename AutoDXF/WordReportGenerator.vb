Imports System
Imports System.IO
Imports System.Collections.Generic
Imports System.Runtime.InteropServices

Public Class WordReportGenerator
    Private Const WdAlignParagraphCenter As Integer = 1
    Private Const WdAutoFitWindow As Integer = 2

    Public Sub GenerateReport(outputPath As String, parts As List(Of SheetMetalPart))
        Dim wordApp As Object = Nothing
        Dim doc As Object = Nothing

        Try
            Dim wordType = Type.GetTypeFromProgID("Word.Application")
            If wordType Is Nothing Then
                Throw New InvalidOperationException("Microsoft Word no está instalado en este equipo.")
            End If

            wordApp = Activator.CreateInstance(wordType)
            wordApp.Visible = False
            doc = wordApp.Documents.Add()

            Dim title = doc.Paragraphs.Add()
            title.Range.Text = "Sheet Metal Parts Report" & Environment.NewLine
            title.Range.Font.Size = 18
            title.Range.Font.Bold = 1
            title.Alignment = WdAlignParagraphCenter

            Dim rows = parts.Count + 1
            Dim cols = 9

            Dim table = doc.Tables.Add(doc.Range(), rows, cols)
            table.Borders.Enable = 1

            Dim headers() As String = {"Preview", "Description", "Material",
                                      "Thickness", "Flat Length", "Flat Width",
                                      "Part Number", "Model State", "Quantity"}

            For i = 0 To headers.Length - 1
                table.Cell(1, i + 1).Range.Text = headers(i)
                table.Cell(1, i + 1).Range.Bold = 1
            Next

            For i = 0 To parts.Count - 1
                Dim part = parts(i)
                Dim row = i + 2

                If Not String.IsNullOrEmpty(part.PreviewImagePath) AndAlso File.Exists(part.PreviewImagePath) Then
                    Dim cell = table.Cell(row, 1)
                    cell.Range.InlineShapes.AddPicture(part.PreviewImagePath)
                    cell.Height = 60
                End If

                table.Cell(row, 2).Range.Text = If(part.Description, "")
                table.Cell(row, 3).Range.Text = If(part.Material, "")
                table.Cell(row, 4).Range.Text = part.Thickness.ToString("F2")
                table.Cell(row, 5).Range.Text = part.FlatPatternLength.ToString("F2")
                table.Cell(row, 6).Range.Text = part.FlatPatternWidth.ToString("F2")
                table.Cell(row, 7).Range.Text = If(part.PartNumber, "")
                table.Cell(row, 8).Range.Text = If(part.ModelStateName, "primary")
                table.Cell(row, 9).Range.Text = part.Quantity.ToString()
            Next

            table.AutoFitBehavior(WdAutoFitWindow)

            doc.SaveAs2(outputPath)

        Finally
            Try
                If doc IsNot Nothing Then
                    doc.Close(False)
                    Marshal.FinalReleaseComObject(doc)
                End If
            Catch
            End Try
            Try
                If wordApp IsNot Nothing Then
                    wordApp.Quit()
                    Marshal.FinalReleaseComObject(wordApp)
                End If
            Catch
            End Try
            GC.Collect()
        End Try
    End Sub
End Class
