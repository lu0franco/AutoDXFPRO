Imports System.IO
Imports System.Collections.Generic
Imports System.Globalization

Public Class DxfDocumentPropertiesInjector
    Public Shared Sub InjectProperties(filePath As String, part As SheetMetalPart, isCurrentFileMirrored As Boolean)
        If Not File.Exists(filePath) Then
            Logger.Write($"  [DxfDocProps] Archivo no encontrado: {filePath}")
            Return
        End If

        Logger.Write($"  [DxfDocProps] Inyectando propiedades en: {Path.GetFileName(filePath)} (IsCurrentMirror={isCurrentFileMirrored})")

        Try
            Dim lines = File.ReadAllLines(filePath)
            Dim pairs As New List(Of KeyValuePair(Of Integer, String))

            Dim idx As Integer = 0
            While idx < lines.Length
                Dim codeStr = lines(idx).Trim()
                Dim code As Integer
                If Integer.TryParse(codeStr, code) AndAlso idx + 1 < lines.Length Then
                    pairs.Add(New KeyValuePair(Of Integer, String)(code, lines(idx + 1)))
                    idx += 2
                Else
                    idx += 1
                End If
            End While

            Dim objectsStartIdx As Integer = -1
            Dim objectsEndIdx As Integer = -1

            For i As Integer = 0 To pairs.Count - 1
                If pairs(i).Key = 0 AndAlso pairs(i).Value.Trim() = "SECTION" Then
                    If i + 1 < pairs.Count AndAlso pairs(i + 1).Key = 2 AndAlso pairs(i + 1).Value.Trim() = "OBJECTS" Then
                        objectsStartIdx = i
                    End If
                ElseIf pairs(i).Key = 0 AndAlso pairs(i).Value.Trim() = "ENDSEC" Then
                    If objectsStartIdx_Found(objectsStartIdx, objectsEndIdx, i) Then
                        objectsEndIdx = i
                        Exit For
                    End If
                End If
            Next

            If objectsStartIdx = -1 Then
                Dim eofIdx As Integer = pairs.FindLastIndex(Function(p) p.Key = 0 AndAlso p.Value.Trim() = "EOF")
                If eofIdx = -1 Then eofIdx = pairs.Count

                Dim newObjects As New List(Of KeyValuePair(Of Integer, String)) From {
                    New KeyValuePair(Of Integer, String)(0, "SECTION"),
                    New KeyValuePair(Of Integer, String)(2, "OBJECTS"),
                    New KeyValuePair(Of Integer, String)(0, "ENDSEC")
                }
                pairs.InsertRange(eofIdx, newObjects)
                objectsEndIdx = eofIdx + 2
            End If

            Dim summaryInfoStart As Integer = -1
            Dim summaryInfoEnd As Integer = -1
            For i As Integer = objectsStartIdx To objectsEndIdx
                If pairs(i).Key = 0 AndAlso pairs(i).Value.Trim() = "SUMMARYINFO" Then
                    summaryInfoStart = i
                    For j As Integer = i + 1 To objectsEndIdx
                        If pairs(j).Key = 0 Then
                            summaryInfoEnd = j - 1
                            Exit For
                        End If
                    Next
                    If summaryInfoEnd = -1 Then summaryInfoEnd = objectsEndIdx - 1
                    Exit For
                End If
            Next

            If summaryInfoStart <> -1 AndAlso summaryInfoEnd <> -1 Then
                pairs.RemoveRange(summaryInfoStart, (summaryInfoEnd - summaryInfoStart) + 1)
                objectsEndIdx -= ((summaryInfoEnd - summaryInfoStart) + 1)
            End If

            Dim metadataPairs As New List(Of KeyValuePair(Of Integer, String))
            Dim propertiesList = GetProperties(part, isCurrentFileMirrored)

            For Each prop In propertiesList
                AddPropertyPair(metadataPairs, prop.Key, prop.Value)
            Next

            If metadataPairs.Count > 0 Then
                Dim newSummaryInfo As New List(Of KeyValuePair(Of Integer, String)) From {
                    New KeyValuePair(Of Integer, String)(0, "SUMMARYINFO"),
                    New KeyValuePair(Of Integer, String)(5, "FFF1"),
                    New KeyValuePair(Of Integer, String)(100, "AcDbDatabaseSummaryInfo")
                }
                newSummaryInfo.AddRange(metadataPairs)
                pairs.InsertRange(objectsEndIdx, newSummaryInfo)
            End If

            Using writer As New StreamWriter(filePath, False)
                For Each pair In pairs
                    writer.WriteLine(pair.Key)
                    writer.WriteLine(pair.Value)
                Next
            End Using

            Logger.Write("  [DxfDocProps] Inyección de metadatos finalizada con éxito.")

        Catch ex As Exception
            Logger.Write($"  [DxfDocProps] ERROR crítico inyectando propiedades: {ex.Message}")
        End Try
    End Sub

    Private Shared Function objectsStartIdx_Found(start As Integer, [end] As Integer, current As Integer) As Boolean
        Return start <> -1 AndAlso [end] = -1 AndAlso current > start
    End Function

    Private Shared Sub AddPropertyPair(list As List(Of KeyValuePair(Of Integer, String)), key As String, value As String)
        Dim safeValue As String = If(String.IsNullOrWhiteSpace(value), "-", value.Trim())
        list.Add(New KeyValuePair(Of Integer, String)(1000, key))
        list.Add(New KeyValuePair(Of Integer, String)(1000, safeValue))
    End Sub

    Private Shared Function GetProperties(part As SheetMetalPart, isCurrentFileMirrored As Boolean) As List(Of KeyValuePair(Of String, String))
        Dim props As New List(Of KeyValuePair(Of String, String))

        props.Add(New KeyValuePair(Of String, String)("PartNumber", If(part.PartNumber, "")))
        props.Add(New KeyValuePair(Of String, String)("StockNumber", If(part.StockNumber, "")))

        ' NUEVO: Agregar ModelState a los metadatos DXF
        props.Add(New KeyValuePair(Of String, String)("MODEL_STATE", If(part.ModelStateName, "primary")))

        props.Add(New KeyValuePair(Of String, String)("MATERIAL_PLANO", If(part.MaterialPlano, part.Material)))

        Dim cantidadUsada As Integer = 0

        If part.Espejado Then
            If isCurrentFileMirrored Then
                cantidadUsada = part.CantidadIzquierda
            Else
                cantidadUsada = part.CantidadDerecha
            End If
        Else
            cantidadUsada = part.Quantity
        End If

        props.Add(New KeyValuePair(Of String, String)("CANTIDAD_USADA", cantidadUsada.ToString()))

        Return props
    End Function
End Class
