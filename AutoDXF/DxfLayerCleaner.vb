Imports System.IO
Imports System.Collections.Generic

''' <summary>
''' Elimina entidades y definiciones de capas específicas de un archivo DXF de forma radical.
''' </summary>
Public Class DxfLayerCleaner
    ''' <summary>
    ''' Elimina por completo las capas indicadas, tanto sus entidades como sus definiciones en TABLES.
    ''' </summary>
    Public Shared Sub DeepCleanLayers(filePath As String, layerNames As String())
        If Not File.Exists(filePath) Then Return

        Logger.Write($"  [DxfLayerCleaner] Limpieza profunda de capas: {String.Join(", ", layerNames)}")

        Try
            ' Convertir nombres a mayúsculas para comparar de forma segura
            Dim targetLayers As New List(Of String)
            For Each name In layerNames
                targetLayers.Add(name.Trim().ToUpper())
            Next

            Dim lines = File.ReadAllLines(filePath)
            Dim pairs As New List(Of KeyValuePair(Of Integer, String))

            Dim idx As Integer = 0
            While idx < lines.Length
                Dim codeLine = lines(idx).Trim()
                Dim code As Integer
                If Integer.TryParse(codeLine, code) AndAlso idx + 1 < lines.Length Then
                    pairs.Add(New KeyValuePair(Of Integer, String)(code, lines(idx + 1)))
                    idx += 2
                Else
                    idx += 1
                End If
            End While

            Dim toRemove As New List(Of Integer)()
            Dim i As Integer = 0

            ' --- FASE 1: Eliminar las definiciones de capa en la sección TABLES ---
            While i < pairs.Count - 2
                ' Buscamos una entrada de tipo LAYER dentro de las tablas
                If pairs(i).Key = 0 AndAlso pairs(i).Value.Trim() = "LAYER" Then
                    Dim layerBlockEnd = FindNextZeroCode(pairs, i)
                    Dim isTargetLayer = False

                    ' Buscamos el código de grupo 2 (nombre de la capa) en este bloque
                    For j As Integer = i To layerBlockEnd
                        If pairs(j).Key = 2 AndAlso targetLayers.Contains(pairs(j).Value.Trim().ToUpper()) Then
                            isTargetLayer = True
                            Exit For
                        End If
                    Next

                    ' Si coincide, marcamos todo el bloque de definición para eliminarlo
                    If isTargetLayer Then
                        For j As Integer = i To layerBlockEnd
                            toRemove.Add(j)
                        Next
                    End If
                    i = layerBlockEnd + 1
                Else
                    i += 1
                End If
            End While

            ' --- FASE 2: Eliminar cualquier entidad remanente asignada a esas capas ---
            i = 0
            While i < pairs.Count - 1
                ' Si encontramos el código 8 (nombre de capa de una entidad)
                If pairs(i).Key = 8 AndAlso targetLayers.Contains(pairs(i).Value.Trim().ToUpper()) Then
                    ' Buscamos dónde empieza y termina esta entidad (código 0)
                    Dim entityStart = FindPreviousZeroCode(pairs, i)
                    Dim entityEnd = FindNextZeroCode(pairs, i)

                    For j As Integer = entityStart To entityEnd
                        ' Usamos un HashSet o validación para no duplicar índices
                        If Not toRemove.Contains(j) Then toRemove.Add(j)
                    Next
                    i = entityEnd + 1
                Else
                    i += 1
                End If
            End While

            If toRemove.Count = 0 Then
                Logger.Write("  [DxfLayerCleaner] No se encontraron rastros de las capas especificadas.")
                Return
            End If

            ' Eliminar de atrás hacia adelante para mantener la integridad de los índices
            toRemove.Sort()
            For j As Integer = toRemove.Count - 1 To 0 Step -1
                pairs.RemoveAt(toRemove(j))
            Next

            ' Sobrescribir el archivo DXF 100% purgado
            Using writer As New StreamWriter(filePath, False)
                For Each pair In pairs
                    writer.WriteLine(pair.Key)
                    writer.WriteLine(pair.Value)
                Next
            End Using

            Logger.Write($"  [DxfLayerCleaner] Éxito: Capas eliminadas por completo de las tablas y entidades.")

        Catch ex As Exception
            Logger.Write($"  [DxfLayerCleaner] Error crítico: {ex.Message}")
        End Try
    End Sub

    Private Shared Function FindNextZeroCode(pairs As List(Of KeyValuePair(Of Integer, String)), startIdx As Integer) As Integer
        For i As Integer = startIdx + 1 To pairs.Count - 1
            If pairs(i).Key = 0 Then
                Return i - 1
            End If
        Next
        Return pairs.Count - 1
    End Function

    Private Shared Function FindPreviousZeroCode(pairs As List(Of KeyValuePair(Of Integer, String)), startIdx As Integer) As Integer
        For i As Integer = startIdx - 1 To 0 Step -1
            If pairs(i).Key = 0 Then
                Return i
            End If
        Next
        Return 0
    End Function
End Class
