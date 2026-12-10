Imports System.IO
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Text.RegularExpressions

Public Class DxfMirror
    ''' <summary>
    ''' Aplica espejo horizontal (flip X) a un archivo DXF.
    ''' Invierte todas las coordenadas X respecto al eje Y (X = -X).
    ''' Maneja: LINE, ARC, CIRCLE, LWPOLYLINE, POLYLINE, INSERT, TEXT, MTEXT, SPLINE.
    ''' </summary>
    Public Shared Sub MirrorHorizontal(filePath As String)
        If Not File.Exists(filePath) Then
            Logger.Write($"  [DxfMirror] Archivo no encontrado: {filePath}")
            Return
        End If

        Logger.Write($"  [DxfMirror] Aplicando espejo horizontal a: {Path.GetFileName(filePath)}")

        Try
            Dim lines = File.ReadAllLines(filePath)
            Dim result = New List(Of String)(lines.Length * 2)

            ' Parsear DXF en pares (código de grupo, valor)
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

            ' Encontrar límites de secciones
            Dim headerStart As Integer = -1
            Dim headerEnd As Integer = -1
            Dim entitiesStart As Integer = -1
            Dim entitiesEnd As Integer = -1
            Dim blocksStart As Integer = -1
            Dim blocksEnd As Integer = -1

            For i As Integer = 0 To pairs.Count - 2
                ' Detectar inicio de secciones
                If pairs(i).Key = 0 AndAlso pairs(i).Value.Trim() = "SECTION" Then
                    If i + 2 < pairs.Count AndAlso pairs(i + 2).Key = 2 Then
                        Dim sectionName = pairs(i + 2).Value.Trim()
                        If sectionName = "HEADER" Then
                            headerStart = i + 3
                        ElseIf sectionName = "ENTITIES" Then
                            entitiesStart = i + 3
                        ElseIf sectionName = "BLOCKS" Then
                            blocksStart = i + 3
                        End If
                    End If
                End If

                ' Detectar fin de secciones
                If pairs(i).Key = 0 AndAlso pairs(i).Value.Trim() = "ENDSEC" Then
                    If headerStart >= 0 AndAlso headerEnd < 0 AndAlso i > headerStart Then
                        headerEnd = i - 1
                    ElseIf entitiesStart >= 0 AndAlso entitiesEnd < 0 AndAlso i > entitiesStart Then
                        entitiesEnd = i - 1
                    ElseIf blocksStart >= 0 AndAlso blocksEnd < 0 AndAlso i > blocksStart Then
                        blocksEnd = i - 1
                    End If
                End If
            Next

            ' Si no encontramos ENTITIES, usar todo el archivo
            If entitiesStart < 0 Then
                Logger.Write("  [DxfMirror] No se encontró sección ENTITIES, procesando todo el archivo")
                entitiesStart = 0
                entitiesEnd = pairs.Count - 1
            End If

            ' Procesar ENTITIES
            If entitiesStart >= 0 AndAlso entitiesEnd >= 0 Then
                ProcessSection(pairs, entitiesStart, entitiesEnd, True)
            End If

            ' Procesar BLOCKS (definiciones de bloques que pueden tener geometría)
            If blocksStart >= 0 AndAlso blocksEnd >= 0 Then
                ProcessSection(pairs, blocksStart, blocksEnd, True)
            End If

            ' Escribir resultado
            Using writer As New StreamWriter(filePath, False)
                For Each pair In pairs
                    writer.WriteLine(pair.Key)
                    writer.WriteLine(pair.Value)
                Next
            End Using

            Logger.Write("  [DxfMirror] Espejo aplicado correctamente")

        Catch ex As Exception
            Logger.Write($"  [DxfMirror] Error: {ex.Message}")
            Throw
        End Try
    End Sub

    Private Shared Sub ProcessSection(pairs As List(Of KeyValuePair(Of Integer, String)), startIdx As Integer, endIdx As Integer, isRoot As Boolean)
        Dim i As Integer = startIdx
        While i <= endIdx
            ' Detectar inicio de entidad (código 0)
            If pairs(i).Key = 0 Then
                Dim entityType = pairs(i).Value.Trim().ToUpperInvariant()
                Dim entityStart = i
                Dim entityEnd = FindEntityEnd(pairs, i, endIdx)

                Select Case entityType
                    Case "LINE"
                        ProcessLine(pairs, entityStart, entityEnd)
                    Case "ARC"
                        ProcessArc(pairs, entityStart, entityEnd)
                    Case "CIRCLE"
                        ProcessCircle(pairs, entityStart, entityEnd)
                    Case "LWPOLYLINE"
                        ProcessLwPolyline(pairs, entityStart, entityEnd)
                    Case "POLYLINE"
                        ProcessPolyline(pairs, entityStart, entityEnd)
                    Case "INSERT"
                        ProcessInsert(pairs, entityStart, entityEnd)
                    Case "TEXT", "MTEXT", "ATTRIB"
                        ProcessText(pairs, entityStart, entityEnd)
                    Case "SPLINE"
                        ProcessSpline(pairs, entityStart, entityEnd)
                    Case "DIMENSION"
                        ProcessDimension(pairs, entityStart, entityEnd)
                    Case "ELLIPSE"
                        ProcessEllipse(pairs, entityStart, entityEnd)
                End Select

                i = entityEnd + 1
            Else
                i += 1
            End If
        End While
    End Sub

    Private Shared Function FindEntityEnd(pairs As List(Of KeyValuePair(Of Integer, String)), startIdx As Integer, maxIdx As Integer) As Integer
        For i As Integer = startIdx + 1 To maxIdx
            If pairs(i).Key = 0 Then
                Return i - 1
            End If
        Next
        Return maxIdx
    End Function

    ' --- Procesadores por tipo de entidad ---

    Private Shared Sub ProcessLine(pairs As List(Of KeyValuePair(Of Integer, String)), startIdx As Integer, endIdx As Integer)
        ' Invertir X de start point (10) y end point (11)
        InvertX(pairs, startIdx, endIdx, 10)
        InvertX(pairs, startIdx, endIdx, 11)
    End Sub

    Private Shared Sub ProcessArc(pairs As List(Of KeyValuePair(Of Integer, String)), startIdx As Integer, endIdx As Integer)
        ' Invertir centro X (10)
        InvertX(pairs, startIdx, endIdx, 10)

        ' Invertir y swap start/end angles
        Dim startAngleIdx As Integer = -1
        Dim endAngleIdx As Integer = -1
        Dim startAngle As Double = 0
        Dim endAngle As Double = 0

        For i As Integer = startIdx To endIdx
            If pairs(i).Key = 50 Then
                startAngleIdx = i
                Double.TryParse(pairs(i).Value, NumberStyles.Float, CultureInfo.InvariantCulture, startAngle)
            ElseIf pairs(i).Key = 51 Then
                endAngleIdx = i
                Double.TryParse(pairs(i).Value, NumberStyles.Float, CultureInfo.InvariantCulture, endAngle)
            End If
        Next

        If startAngleIdx >= 0 AndAlso endAngleIdx >= 0 Then
            ' Para espejo horizontal: newStart = 180 - end, newEnd = 180 - start
            Dim newStart = NormalizeAngle(180.0 - endAngle)
            Dim newEnd = NormalizeAngle(180.0 - startAngle)
            pairs(startAngleIdx) = New KeyValuePair(Of Integer, String)(50, newStart.ToString("F6", CultureInfo.InvariantCulture))
            pairs(endAngleIdx) = New KeyValuePair(Of Integer, String)(51, newEnd.ToString("F6", CultureInfo.InvariantCulture))
        End If
    End Sub

    Private Shared Sub ProcessCircle(pairs As List(Of KeyValuePair(Of Integer, String)), startIdx As Integer, endIdx As Integer)
        ' Invertir centro X (10)
        InvertX(pairs, startIdx, endIdx, 10)
    End Sub

    Private Shared Sub ProcessLwPolyline(pairs As List(Of KeyValuePair(Of Integer, String)), startIdx As Integer, endIdx As Integer)
        ' Invertir todas las X de vértices (10) y bulges (42)
        For i As Integer = startIdx To endIdx
            If pairs(i).Key = 10 Then
                InvertValue(pairs, i)
            ElseIf pairs(i).Key = 42 Then
                ' Invertir signo del bulge
                InvertValue(pairs, i)
            End If
        Next
    End Sub

    Private Shared Sub ProcessPolyline(pairs As List(Of KeyValuePair(Of Integer, String)), startIdx As Integer, endIdx As Integer)
        ' POLYLINE tiene vértices en sub-entidades VERTEX
        ' Procesar recursivamente hasta encontrar SEQEND
        Dim i As Integer = startIdx
        While i <= endIdx
            If pairs(i).Key = 0 Then
                Dim subType = pairs(i).Value.Trim().ToUpperInvariant()
                If subType = "VERTEX" Then
                    ' Invertir X del vértice (10)
                    InvertX(pairs, i, endIdx, 10)
                    ' Encontrar fin de este VERTEX
                    Dim vertexEnd = FindEntityEnd(pairs, i, endIdx)
                    i = vertexEnd + 1
                ElseIf subType = "SEQEND" Then
                    i += 1
                Else
                    i += 1
                End If
            Else
                i += 1
            End If
        End While
    End Sub

    Private Shared Sub ProcessInsert(pairs As List(Of KeyValuePair(Of Integer, String)), startIdx As Integer, endIdx As Integer)
        ' Invertir punto de inserción X (10)
        InvertX(pairs, startIdx, endIdx, 10)

        ' Invertir ángulo de rotación (50) si existe
        For i As Integer = startIdx To endIdx
            If pairs(i).Key = 50 Then
                Dim angle As Double = 0
                If Double.TryParse(pairs(i).Value, NumberStyles.Float, CultureInfo.InvariantCulture, angle) Then
                    Dim newAngle = NormalizeAngle(180.0 - angle)
                    pairs(i) = New KeyValuePair(Of Integer, String)(50, newAngle.ToString("F6", CultureInfo.InvariantCulture))
                End If
            End If
        Next

        ' Para espejo horizontal, scale X (código 41) debe invertirse
        For i As Integer = startIdx To endIdx
            If pairs(i).Key = 41 Then ' Scale X
                InvertValue(pairs, i)
            End If
        Next
    End Sub

    Private Shared Sub ProcessText(pairs As List(Of KeyValuePair(Of Integer, String)), startIdx As Integer, endIdx As Integer)
        ' Invertir punto de inserción X (10)
        InvertX(pairs, startIdx, endIdx, 10)

        ' Invertir ángulo de rotación (50)
        For i As Integer = startIdx To endIdx
            If pairs(i).Key = 50 Then
                Dim angle As Double = 0
                If Double.TryParse(pairs(i).Value, NumberStyles.Float, CultureInfo.InvariantCulture, angle) Then
                    Dim newAngle = NormalizeAngle(180.0 - angle)
                    pairs(i) = New KeyValuePair(Of Integer, String)(50, newAngle.ToString("F6", CultureInfo.InvariantCulture))
                End If
            End If
        Next

        ' Para MTEXT, también invertir X de alignment point (11)
        InvertX(pairs, startIdx, endIdx, 11)
    End Sub

    Private Shared Sub ProcessSpline(pairs As List(Of KeyValuePair(Of Integer, String)), startIdx As Integer, endIdx As Integer)
        ' Invertir puntos de control X (10) y puntos de ajuste X (11)
        For i As Integer = startIdx To endIdx
            If pairs(i).Key = 10 OrElse pairs(i).Key = 11 Then
                InvertValue(pairs, i)
            End If
        Next
    End Sub

    Private Shared Sub ProcessDimension(pairs As List(Of KeyValuePair(Of Integer, String)), startIdx As Integer, endIdx As Integer)
        ' Invertir puntos de definición X (10, 11, 12, 13, 14, 15)
        For i As Integer = startIdx To endIdx
            If pairs(i).Key >= 10 AndAlso pairs(i).Key <= 15 Then
                InvertValue(pairs, i)
            End If
        Next

        ' Invertir ángulo de rotación (50)
        For i As Integer = startIdx To endIdx
            If pairs(i).Key = 50 Then
                Dim angle As Double = 0
                If Double.TryParse(pairs(i).Value, NumberStyles.Float, CultureInfo.InvariantCulture, angle) Then
                    Dim newAngle = NormalizeAngle(180.0 - angle)
                    pairs(i) = New KeyValuePair(Of Integer, String)(50, newAngle.ToString("F6", CultureInfo.InvariantCulture))
                End If
            End If
        Next
    End Sub

    Private Shared Sub ProcessEllipse(pairs As List(Of KeyValuePair(Of Integer, String)), startIdx As Integer, endIdx As Integer)
        ' Invertir centro X (10)
        InvertX(pairs, startIdx, endIdx, 10)
        ' Invertir vector mayor X (11)
        InvertX(pairs, startIdx, endIdx, 11)
    End Sub

    ' --- Helpers ---

    Private Shared Sub InvertX(pairs As List(Of KeyValuePair(Of Integer, String)), startIdx As Integer, endIdx As Integer, code As Integer)
        For i As Integer = startIdx To endIdx
            If pairs(i).Key = code Then
                InvertValue(pairs, i)
                Return
            End If
        Next
    End Sub

    Private Shared Sub InvertValue(pairs As List(Of KeyValuePair(Of Integer, String)), idx As Integer)
        Dim d As Double
        If Double.TryParse(pairs(idx).Value, NumberStyles.Float, CultureInfo.InvariantCulture, d) Then
            pairs(idx) = New KeyValuePair(Of Integer, String)(pairs(idx).Key, (-d).ToString(CultureInfo.InvariantCulture))
        End If
    End Sub

    Private Shared Function NormalizeAngle(angle As Double) As Double
        While angle < 0
            angle += 360
        End While
        While angle >= 360
            angle -= 360
        End While
        Return angle
    End Function
End Class
