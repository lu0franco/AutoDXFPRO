Imports Inventor
Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq

Public Class FlatPatternGenerator
    Private ReadOnly _inventor As Inventor.Application

    Public Sub New(inventor As Inventor.Application)
        _inventor = inventor
    End Sub

    Private Structure Pt2D
        Public X As Double
        Public Y As Double
        Public Sub New(xVal As Double, yVal As Double)
            X = xVal
            Y = yVal
        End Sub
    End Structure

    Private Class LinearEdgeCandidate
        Public Property EdgeObj As Edge
        Public Property AngleRad As Double
        Public Property LengthCm As Double
    End Class

    Private Structure SymmetryScores
        Public ErrMirX As Double     ' Espejo horizontal (1 - x, y) -> DER vs IZQ lado a lado
        Public ErrMirY As Double     ' Espejo vertical (x, 1 - y) -> invertido 180°
        Public ErrIdent As Double    ' Idéntico (x, y) -> sin espejar
        Public ErrRot180 As Double   ' Rotado 180° sin espejar (1 - x, 1 - y)

        Public ReadOnly Property BestAnyError As Double
            Get
                Return Math.Min(Math.Min(ErrMirX, ErrMirY), Math.Min(ErrIdent, ErrRot180))
            End Get
        End Property
    End Structure

    Public Function GetOrCreateFlatPattern(partDoc As PartDocument) As Object
        Logger.Write($"  GetOrCreateFlatPattern para: {partDoc.DisplayName}")

        Dim sheetMetalDef = TryCast(partDoc.ComponentDefinition, SheetMetalComponentDefinition)
        If sheetMetalDef Is Nothing Then
            Logger.Write("    ERROR: No es SheetMetalComponentDefinition")
            Throw New InvalidOperationException("No es una pieza de chapa")
        End If

        If Not sheetMetalDef.HasFlatPattern Then
            Try
                sheetMetalDef.Unfold()
                Try
                    If sheetMetalDef.FlatPattern IsNot Nothing Then
                        sheetMetalDef.FlatPattern.ExitEdit()
                    End If
                Catch
                End Try
            Catch ex As Exception
                Logger.Write($"    ERROR en Unfold(): {ex.Message}")
            End Try
        End If

        Try
            Return sheetMetalDef.FlatPattern
        Catch
            Return Nothing
        End Try
    End Function

    Public Sub ExportFlatPatternToImage(partDoc As PartDocument, outputPath As String)
        Dim sheetMetalDef = TryCast(partDoc.ComponentDefinition, SheetMetalComponentDefinition)
        If sheetMetalDef Is Nothing Then Return

        Try
            Dim flatPattern = TryCast(GetOrCreateFlatPattern(partDoc), FlatPattern)
            If flatPattern IsNot Nothing Then
                Dim oOptions = _inventor.TransientObjects.CreateNameValueMap()
                oOptions.Add("FlatPatternView", True)
                oOptions.Add("IncludeBendAnnotations", True)

                partDoc.SaveCopyAs(outputPath, oOptions)
            End If
        Catch ex As Exception
            Throw New Exception($"Error generando flat pattern: {ex.Message}")
        End Try
    End Sub

    Public Function AlignMirrorParts(parts As List(Of SheetMetalPart)) As String
        If parts Is Nothing OrElse parts.Count = 0 Then
            Return "No hay piezas seleccionadas para revisar."
        End If

        Logger.Write($"=== INICIO Alinear Bordes / Simetrías ({parts.Count} piezas) ===")

        Dim checkedPairs As Integer = 0
        Dim alignedCount As Integer = 0
        Dim alreadyOkCount As Integer = 0
        Dim failedNames As New List(Of String)()

        Dim prevScreenUpdating As Boolean = True
        Try
            prevScreenUpdating = _inventor.ScreenUpdating
            _inventor.ScreenUpdating = False
        Catch
        End Try

        Try
            For Each part In parts
                If part.PartDocument Is Nothing Then Continue For

                Dim origDoc As PartDocument = part.PartDocument
                Dim mirDoc As PartDocument = Nothing

                If part.MirrorPartDocument IsNot Nothing Then
                    Try
                        If Not String.Equals(part.MirrorPartDocument.FullDocumentName, part.PartDocument.FullDocumentName, StringComparison.OrdinalIgnoreCase) Then
                            mirDoc = part.MirrorPartDocument
                        End If
                    Catch
                        If part.MirrorPartDocument IsNot part.PartDocument Then
                            mirDoc = part.MirrorPartDocument
                        End If
                    End Try
                End If

                ' Si la pieza seleccionada es una derivada en espejo sin par vinculado, buscar su pieza origen derivada
                If mirDoc Is Nothing Then
                    Dim derivedSrc = GetDerivedMirrorSourceDocument(part.PartDocument)
                    If derivedSrc IsNot Nothing Then
                        origDoc = derivedSrc
                        mirDoc = part.PartDocument
                    End If
                End If

                If mirDoc Is Nothing Then Continue For

                checkedPairs += 1
                Dim statusNote As String = ""
                Try
                    Dim changed As Boolean = AlignMirrorFlatPatternToOriginal(origDoc, mirDoc, statusNote)
                    If changed Then
                        alignedCount += 1
                        Logger.Write($"  [Alinear] CORREGIDA simetría {part.PartNumber} ({mirDoc.DisplayName}): {statusNote}")
                    Else
                        alreadyOkCount += 1
                        Logger.Write($"  [Alinear] OK {part.PartNumber} ({mirDoc.DisplayName}): {statusNote}")
                    End If

                    ' Refrescar dimensiones cacheadas en el objeto
                    Dim dimsOrig = GetFlatPatternDimensions(origDoc)
                    If dimsOrig.Item1 > 0.1 Then
                        part.FlatPatternLength = dimsOrig.Item1 * 10.0
                        part.FlatPatternWidth = dimsOrig.Item2 * 10.0
                        part.HasFlatPattern = True
                    End If
                Catch ex As Exception
                    failedNames.Add($"{part.PartNumber}: {ex.Message}")
                    Logger.Write($"  [Alinear] ERROR en {part.PartNumber}: {ex.Message}")
                End Try
            Next
        Finally
            Try
                _inventor.ScreenUpdating = prevScreenUpdating
            Catch
            End Try
        End Try

        Logger.Write($"=== FIN Alinear Bordes: revisadas={checkedPairs}, corregidas={alignedCount}, yaOk={alreadyOkCount}, errores={failedNames.Count} ===")

        If checkedPairs = 0 Then
            Return "No se encontraron piezas de simetría con archivo espejo separado para alinear."
        End If

        Dim summary As String = $"Simetrías revisadas: {checkedPairs} | Alineadas: {alignedCount} | Ya correctas: {alreadyOkCount}"
        If failedNames.Count > 0 Then
            summary &= $" | Con error: {failedNames.Count}"
        End If
        Return summary
    End Function

    Public Function AlignMirrorFlatPatternToOriginal(origDoc As PartDocument, mirDoc As PartDocument, ByRef statusNote As String) As Boolean
        Dim smOrig = TryCast(origDoc.ComponentDefinition, SheetMetalComponentDefinition)
        Dim smMir = TryCast(mirDoc.ComponentDefinition, SheetMetalComponentDefinition)
        If smOrig Is Nothing OrElse smMir Is Nothing Then
            statusNote = "No es componente de chapa"
            Return False
        End If

        Dim flatOrig = TryCast(GetOrCreateFlatPattern(origDoc), FlatPattern)
        Dim flatMir = TryCast(GetOrCreateFlatPattern(mirDoc), FlatPattern)
        If flatOrig Is Nothing OrElse flatMir Is Nothing Then
            statusNote = "No se pudo generar el desarrollo"
            Return False
        End If

        Dim origW As Double = 0.0
        Dim origH As Double = 0.0
        Dim origPts = ExtractNormalizedProfile(flatOrig, origW, origH)
        If origW <= 0.01 OrElse origH <= 0.01 OrElse origPts.Count = 0 Then
            statusNote = "Sin geometría de referencia en pieza original"
            Return False
        End If

        Dim mirW As Double = 0.0
        Dim mirH As Double = 0.0
        Dim curMirPts = ExtractNormalizedProfile(flatMir, mirW, mirH)
        Dim curScores = EvaluateSymmetry(origPts, curMirPts)
        Dim curDimsMatch As Boolean = (Math.Abs(mirW - origW) <= 0.15 AndAlso Math.Abs(mirH - origH) <= 0.15)

        ' Si ya coincide ancho, largo y es espejo horizontal exacto (DER vs IZQ), no modificar
        If curDimsMatch AndAlso curScores.ErrMirX <= 0.035 AndAlso curScores.ErrMirX <= curScores.ErrMirY + 0.005 Then
            SyncLargoAnchoProperties(mirDoc, flatMir)
            statusNote = $"Ya coincide ({mirW * 10.0:0.#}x{mirH * 10.0:0.#} mm)"
            Return False
        End If

        ' Recolectar puntos crudos 2D y aristas lineales candidatas de flatMir
        Dim rawMirPts = ExtractRawPoints2D(flatMir)
        Dim candidates = CollectUniqueLinearEdgeCandidates(flatMir)
        If candidates.Count = 0 OrElse rawMirPts.Count = 0 Then
            statusNote = "No se encontraron aristas rectas en la simetría"
            Return False
        End If

        ' Evaluar matemáticamente cada ángulo de arista candidato (Horizontal y Vertical) antes de tocar el modelo
        Dim bestCandidate As LinearEdgeCandidate = Nothing
        Dim bestAlignType As AlignmentTypeEnum = AlignmentTypeEnum.kHorizontalAlignment
        Dim bestScore As Double = Double.MaxValue
        Dim bestDimErr As Double = Double.MaxValue

        For Each cand In candidates
            For Each alignType In New AlignmentTypeEnum() {AlignmentTypeEnum.kHorizontalAlignment, AlignmentTypeEnum.kVerticalAlignment}
                Dim rotAngle As Double = If(alignType = AlignmentTypeEnum.kHorizontalAlignment, -cand.AngleRad, (Math.PI / 2.0) - cand.AngleRad)
                Dim rotW As Double = 0.0
                Dim rotH As Double = 0.0
                Dim rotNormPts = RotateAndNormalizePoints(rawMirPts, rotAngle, rotW, rotH)

                Dim dimErr As Double = Math.Abs(rotW - origW) + Math.Abs(rotH - origH)
                If Math.Abs(rotW - origW) <= 0.25 AndAlso Math.Abs(rotH - origH) <= 0.25 Then
                    Dim sc = EvaluateSymmetry(origPts, rotNormPts)
                    Dim anyErr As Double = sc.BestAnyError
                    If anyErr < bestScore - 0.005 OrElse (Math.Abs(anyErr - bestScore) <= 0.005 AndAlso dimErr < bestDimErr) Then
                        bestScore = anyErr
                        bestDimErr = dimErr
                        bestCandidate = cand
                        bestAlignType = alignType
                    End If
                End If
            Next
        Next

        ' Fallback si ninguna arista logró coincidencia exacta de tamaño: alinear a la arista más larga que mejor aproxime las dimensiones
        If bestCandidate Is Nothing Then
            For Each cand In candidates
                For Each alignType In New AlignmentTypeEnum() {AlignmentTypeEnum.kHorizontalAlignment, AlignmentTypeEnum.kVerticalAlignment}
                    Dim rotAngle As Double = If(alignType = AlignmentTypeEnum.kHorizontalAlignment, -cand.AngleRad, (Math.PI / 2.0) - cand.AngleRad)
                    Dim rotW As Double = 0.0
                    Dim rotH As Double = 0.0
                    Dim rotNormPts = RotateAndNormalizePoints(rawMirPts, rotAngle, rotW, rotH)
                    Dim dimErr As Double = Math.Abs(rotW - origW) + Math.Abs(rotH - origH)
                    Dim sc = EvaluateSymmetry(origPts, rotNormPts)
                    Dim combined As Double = sc.BestAnyError + dimErr * 0.05
                    If combined < bestScore Then
                        bestScore = combined
                        bestDimErr = dimErr
                        bestCandidate = cand
                        bestAlignType = alignType
                    End If
                Next
            Next
        End If

        If bestCandidate Is Nothing Then
            statusNote = "Sin arista candidata válida"
            Return False
        End If

        ' Aplicar la orientación ganadora en FlatPatternOrientations de mirDoc
        Dim didEditMode As Boolean = False
        Try
            Dim orient As Inventor.FlatPatternOrientation = GetOrCreateEditableOrientation(flatMir, "AutoDXF_MirrorAlign")
            If orient Is Nothing Then
                statusNote = "No se pudo obtener FlatPatternOrientation editable"
                Return False
            End If

            Try
                orient.FlipBaseFace = False
            Catch
            End Try
            Try
                orient.FlipAlignmentAxis = False
            Catch
            End Try
            Try
                orient.AlignmentRotation.Expression = "0 deg"
            Catch
            End Try

            Try
                orient.AlignmentAxis = bestCandidate.EdgeObj
                orient.AlignmentType = bestAlignType
            Catch
                ' Algunos archivos requieren entrar en edición del flat pattern para reasignar AlignmentAxis
                flatMir.Edit()
                didEditMode = True
                orient = GetOrCreateEditableOrientation(flatMir, "AutoDXF_MirrorAlign")
                Dim refreshedCandidates = CollectUniqueLinearEdgeCandidates(flatMir)
                Dim refreshedEdge = refreshedCandidates.OrderBy(Function(c) Math.Abs(c.AngleRad - bestCandidate.AngleRad) + Math.Abs(c.LengthCm - bestCandidate.LengthCm) * 0.01).FirstOrDefault()
                If refreshedEdge IsNot Nothing Then
                    orient.AlignmentAxis = refreshedEdge.EdgeObj
                Else
                    orient.AlignmentAxis = bestCandidate.EdgeObj
                End If
                orient.AlignmentType = bestAlignType
            End Try

            SafeUpdatePart(mirDoc)

            ' Re-evaluar si es necesario FlipBaseFace o FlipAlignmentAxis para lograr espejo horizontal exacto (DER vs IZQ)
            Dim afterW As Double = 0.0
            Dim afterH As Double = 0.0
            Dim afterPts = ExtractNormalizedProfile(flatMir, afterW, afterH)
            Dim scAfter = EvaluateSymmetry(origPts, afterPts)

            Dim bestMirErr As Double = Math.Min(scAfter.ErrMirX, scAfter.ErrMirY)
            Dim bestNonMirErr As Double = Math.Min(scAfter.ErrIdent, scAfter.ErrRot180)

            ' Si quedó del lado no espejado (cara invertida), aplicar FlipBaseFace
            If bestNonMirErr + 0.01 < bestMirErr Then
                Try
                    orient.FlipBaseFace = Not orient.FlipBaseFace
                    SafeUpdatePart(mirDoc)
                    afterPts = ExtractNormalizedProfile(flatMir, afterW, afterH)
                    scAfter = EvaluateSymmetry(origPts, afterPts)
                Catch
                End Try
            End If

            ' Si quedó espejado verticalmente (180° invertido respecto al original), aplicar FlipAlignmentAxis
            If scAfter.ErrMirY + 0.008 < scAfter.ErrMirX Then
                Try
                    orient.FlipAlignmentAxis = Not orient.FlipAlignmentAxis
                    SafeUpdatePart(mirDoc)
                    afterPts = ExtractNormalizedProfile(flatMir, afterW, afterH)
                    scAfter = EvaluateSymmetry(origPts, afterPts)
                Catch
                End Try
            End If

            If didEditMode Then
                Try
                    flatMir.ExitEdit()
                Catch
                End Try
                didEditMode = False
            End If

            SyncLargoAnchoProperties(mirDoc, flatMir)

            Try
                mirDoc.Save()
            Catch
            End Try

            statusNote = $"Alineado de {mirW * 10.0:0.#}x{mirH * 10.0:0.#} mm a {afterW * 10.0:0.#}x{afterH * 10.0:0.#} mm (orig: {origW * 10.0:0.#}x{origH * 10.0:0.#} mm)"
            Return True
        Finally
            If didEditMode Then
                Try
                    flatMir.ExitEdit()
                Catch
                End Try
            End If
        End Try
    End Function

    Public Sub OrientFlatPattern(partDoc As PartDocument, orientation As FlatPatternOrientation)
        Dim sheetMetalDef = TryCast(partDoc.ComponentDefinition, SheetMetalComponentDefinition)
        Dim flatPattern = TryCast(GetOrCreateFlatPattern(partDoc), FlatPattern)
        If flatPattern Is Nothing Then Return

        Select Case orientation
            Case FlatPatternOrientation.AlignLongestEdge
                AlignToLongestEdge(partDoc, flatPattern, AlignmentTypeEnum.kHorizontalAlignment)
            Case FlatPatternOrientation.AlignShortestEdge
                AlignToLongestEdge(partDoc, flatPattern, AlignmentTypeEnum.kVerticalAlignment)
            Case FlatPatternOrientation.FlipHorizontal
                Try
                    flatPattern.FlatPatternOrientations.ActiveFlatPatternOrientation.FlipAlignmentAxis = Not flatPattern.FlatPatternOrientations.ActiveFlatPatternOrientation.FlipAlignmentAxis
                    SafeUpdatePart(partDoc)
                Catch
                End Try
            Case FlatPatternOrientation.FlipVertical
                Try
                    flatPattern.FlatPatternOrientations.ActiveFlatPatternOrientation.FlipBaseFace = Not flatPattern.FlatPatternOrientations.ActiveFlatPatternOrientation.FlipBaseFace
                    SafeUpdatePart(partDoc)
                Catch
                End Try
        End Select
    End Sub

    Private Sub AlignToLongestEdge(partDoc As PartDocument, flatPattern As FlatPattern, alignType As AlignmentTypeEnum)
        Dim candidates = CollectUniqueLinearEdgeCandidates(flatPattern)
        If candidates.Count = 0 Then Return

        Dim orient = GetOrCreateEditableOrientation(flatPattern, "AutoDXF_LongestEdge")
        If orient Is Nothing Then Return

        Try
            orient.AlignmentAxis = candidates(0).EdgeObj
            orient.AlignmentType = alignType
            SafeUpdatePart(partDoc)
        Catch
        End Try
    End Sub

    Private Function GetOrCreateEditableOrientation(flatPattern As FlatPattern, customName As String) As Inventor.FlatPatternOrientation
        Try
            Dim orientations = flatPattern.FlatPatternOrientations
            Dim targetOrient As Inventor.FlatPatternOrientation = Nothing
            Try
                targetOrient = orientations.Item(customName)
            Catch
                targetOrient = orientations.ActiveFlatPatternOrientation.Copy(customName)
            End Try
            If targetOrient IsNot Nothing Then
                targetOrient.Activate()
                Return targetOrient
            End If
        Catch
        End Try

        Try
            Return flatPattern.FlatPatternOrientations.ActiveFlatPatternOrientation
        Catch
            Return Nothing
        End Try
    End Function

    Private Function GetDerivedMirrorSourceDocument(partDoc As PartDocument) As PartDocument
        Try
            Dim refComponents = partDoc.ComponentDefinition.ReferenceComponents
            If refComponents IsNot Nothing AndAlso refComponents.DerivedPartComponents.Count > 0 Then
                For Each derived As DerivedPartComponent In refComponents.DerivedPartComponents
                    Try
                        Dim defObj As Object = derived.Definition
                        If defObj IsNot Nothing AndAlso CBool(defObj.Mirror) Then
                            Dim refDoc = TryCast(derived.ReferencedDocumentDescriptor.ReferencedDocument, PartDocument)
                            If refDoc IsNot Nothing AndAlso Not String.Equals(refDoc.FullDocumentName, partDoc.FullDocumentName, StringComparison.OrdinalIgnoreCase) Then
                                Return refDoc
                            End If
                        End If
                    Catch
                    End Try
                Next
            End If
        Catch
        End Try
        Return Nothing
    End Function

    Private Function CollectUniqueLinearEdgeCandidates(flatPattern As FlatPattern) As List(Of LinearEdgeCandidate)
        Dim allLinear As New List(Of LinearEdgeCandidate)()
        Dim edgeSources As New List(Of IEnumerable(Of Edge))()

        Try
            If flatPattern.TopFace IsNot Nothing Then
                edgeSources.Add(flatPattern.TopFace.Edges.Cast(Of Edge)())
            End If
        Catch
        End Try
        Try
            If flatPattern.Body IsNot Nothing Then
                edgeSources.Add(flatPattern.Body.Edges.Cast(Of Edge)())
            End If
        Catch
        End Try

        For Each src In edgeSources
            For Each ed As Edge In src
                Try
                    If ed.GeometryType <> CurveTypeEnum.kLineSegmentCurve Then Continue For
                    Dim eval = ed.Evaluator
                    If eval Is Nothing Then Continue For

                    Dim minParam As Double = 0.0
                    Dim maxParam As Double = 0.0
                    eval.GetParamExtents(minParam, maxParam)

                    Dim params(1) As Double
                    params(0) = minParam
                    params(1) = maxParam
                    Dim ptCoords(5) As Double
                    eval.GetPointAtParam(params, ptCoords)

                    Dim dx As Double = ptCoords(3) - ptCoords(0)
                    Dim dy As Double = ptCoords(4) - ptCoords(1)
                    Dim dz As Double = ptCoords(5) - ptCoords(2)
                    If Math.Abs(dz) > 0.01 Then Continue For

                    Dim len As Double = Math.Sqrt(dx * dx + dy * dy)
                    If len < 0.2 Then Continue For

                    Dim ang As Double = Math.Atan2(dy, dx)
                    ' Normalizar ángulo a [0, PI)
                    While ang < 0.0
                        ang += Math.PI
                    End While
                    While ang >= Math.PI
                        ang -= Math.PI
                    End While

                    allLinear.Add(New LinearEdgeCandidate With {
                        .EdgeObj = ed,
                        .AngleRad = ang,
                        .LengthCm = len
                    })
                Catch
                End Try
            Next

            ' Si encontramos aristas planas en TopFace, ya son suficientes y más limpias
            If allLinear.Count > 0 Then Exit For
        Next

        ' Agrupar por ángulo único (~0.4 grados) conservando la arista más larga de cada dirección
        allLinear = allLinear.OrderByDescending(Function(c) c.LengthCm).ToList()
        Dim unique As New List(Of LinearEdgeCandidate)()
        Const angTolRad As Double = 0.007

        For Each cand In allLinear
            Dim existsAngle As Boolean = unique.Any(Function(u)
                                                        Dim d = Math.Abs(u.AngleRad - cand.AngleRad)
                                                        Return d <= angTolRad OrElse Math.Abs(d - Math.PI) <= angTolRad
                                                    End Function)
            If Not existsAngle Then
                unique.Add(cand)
            End If
        Next

        Return unique
    End Function

    Private Function ExtractRawPoints2D(flatPattern As FlatPattern) As List(Of Pt2D)
        Dim raw As New List(Of Pt2D)()
        Dim seen As New List(Of Pt2D)()

        Dim addPt = Sub(px As Double, py As Double)
                        For Each s In seen
                            If Math.Abs(s.X - px) <= 0.02 AndAlso Math.Abs(s.Y - py) <= 0.02 Then
                                Return
                            End If
                        Next
                        Dim pt As New Pt2D(px, py)
                        seen.Add(pt)
                        raw.Add(pt)
                    End Sub

        Dim edgesToScan As IEnumerable(Of Edge) = Nothing
        Try
            If flatPattern.TopFace IsNot Nothing Then
                edgesToScan = flatPattern.TopFace.Edges.Cast(Of Edge)()
            End If
        Catch
        End Try
        If edgesToScan Is Nothing Then
            Try
                If flatPattern.Body IsNot Nothing Then
                    edgesToScan = flatPattern.Body.Edges.Cast(Of Edge)()
                End If
            Catch
            End Try
        End If

        If edgesToScan Is Nothing Then Return raw

        For Each ed As Edge In edgesToScan
            Try
                Dim eval = ed.Evaluator
                If eval Is Nothing Then Continue For
                Dim pMin As Double = 0.0
                Dim pMax As Double = 0.0
                eval.GetParamExtents(pMin, pMax)
                Dim pMid As Double = (pMin + pMax) / 2.0

                Dim params(2) As Double
                params(0) = pMin
                params(1) = pMid
                params(2) = pMax
                Dim coords(8) As Double
                eval.GetPointAtParam(params, coords)
                addPt(coords(0), coords(1))
                addPt(coords(3), coords(4))
                addPt(coords(6), coords(7))
            Catch
            End Try
        Next

        Return raw
    End Function

    Private Function ExtractNormalizedProfile(flatPattern As FlatPattern, ByRef outWidthCm As Double, ByRef outHeightCm As Double) As List(Of Pt2D)
        Dim raw = ExtractRawPoints2D(flatPattern)
        Dim result As New List(Of Pt2D)()

        Dim minX As Double = Double.MaxValue
        Dim maxX As Double = Double.MinValue
        Dim minY As Double = Double.MaxValue
        Dim maxY As Double = Double.MinValue

        Try
            Dim rb As Box = If(flatPattern.Body IsNot Nothing, flatPattern.Body.RangeBox, flatPattern.RangeBox)
            If rb IsNot Nothing Then
                minX = rb.MinPoint.X
                maxX = rb.MaxPoint.X
                minY = rb.MinPoint.Y
                maxY = rb.MaxPoint.Y
            End If
        Catch
        End Try

        If minX >= maxX OrElse minY >= maxY Then
            If raw.Count = 0 Then Return result
            minX = raw.Min(Function(p) p.X)
            maxX = raw.Max(Function(p) p.X)
            minY = raw.Min(Function(p) p.Y)
            maxY = raw.Max(Function(p) p.Y)
        End If

        outWidthCm = Math.Max(0.0, maxX - minX)
        outHeightCm = Math.Max(0.0, maxY - minY)
        If outWidthCm <= 0.001 OrElse outHeightCm <= 0.001 Then Return result

        For Each p In raw
            result.Add(New Pt2D((p.X - minX) / outWidthCm, (p.Y - minY) / outHeightCm))
        Next
        Return result
    End Function

    Private Function RotateAndNormalizePoints(rawPts As List(Of Pt2D), angleRad As Double, ByRef outWidthCm As Double, ByRef outHeightCm As Double) As List(Of Pt2D)
        Dim cosA As Double = Math.Cos(angleRad)
        Dim sinA As Double = Math.Sin(angleRad)

        Dim rotPts As New List(Of Pt2D)(rawPts.Count)
        Dim minX As Double = Double.MaxValue
        Dim maxX As Double = Double.MinValue
        Dim minY As Double = Double.MaxValue
        Dim maxY As Double = Double.MinValue

        For Each p In rawPts
            Dim rx As Double = p.X * cosA - p.Y * sinA
            Dim ry As Double = p.X * sinA + p.Y * cosA
            rotPts.Add(New Pt2D(rx, ry))
            If rx < minX Then minX = rx
            If rx > maxX Then maxX = rx
            If ry < minY Then minY = ry
            If ry > maxY Then maxY = ry
        Next

        outWidthCm = Math.Max(0.0, maxX - minX)
        outHeightCm = Math.Max(0.0, maxY - minY)
        Dim norm As New List(Of Pt2D)(rotPts.Count)
        If outWidthCm <= 0.001 OrElse outHeightCm <= 0.001 Then Return norm

        For Each rp In rotPts
            norm.Add(New Pt2D((rp.X - minX) / outWidthCm, (rp.Y - minY) / outHeightCm))
        Next
        Return norm
    End Function

    Private Function EvaluateSymmetry(origPts As List(Of Pt2D), mirPts As List(Of Pt2D)) As SymmetryScores
        Dim scores As New SymmetryScores With {
            .ErrMirX = Double.MaxValue,
            .ErrMirY = Double.MaxValue,
            .ErrIdent = Double.MaxValue,
            .ErrRot180 = Double.MaxValue
        }
        If origPts.Count = 0 OrElse mirPts.Count = 0 Then Return scores

        Dim sumMirX As Double = 0.0
        Dim sumMirY As Double = 0.0
        Dim sumIdent As Double = 0.0
        Dim sumRot180 As Double = 0.0

        For Each op In origPts
            Dim dMirX As Double = Double.MaxValue
            Dim dMirY As Double = Double.MaxValue
            Dim dIdent As Double = Double.MaxValue
            Dim dRot180 As Double = Double.MaxValue

            Dim txMirX As Double = 1.0 - op.X
            Dim tyMirY As Double = 1.0 - op.Y

            For Each mp In mirPts
                Dim dx1 = txMirX - mp.X
                Dim dy1 = op.Y - mp.Y
                Dim dist1 = Math.Sqrt(dx1 * dx1 + dy1 * dy1)
                If dist1 < dMirX Then dMirX = dist1

                Dim dx2 = op.X - mp.X
                Dim dy2 = tyMirY - mp.Y
                Dim dist2 = Math.Sqrt(dx2 * dx2 + dy2 * dy2)
                If dist2 < dMirY Then dMirY = dist2

                Dim dx3 = op.X - mp.X
                Dim dy3 = op.Y - mp.Y
                Dim dist3 = Math.Sqrt(dx3 * dx3 + dy3 * dy3)
                If dist3 < dIdent Then dIdent = dist3

                Dim dx4 = txMirX - mp.X
                Dim dy4 = tyMirY - mp.Y
                Dim dist4 = Math.Sqrt(dx4 * dx4 + dy4 * dy4)
                If dist4 < dRot180 Then dRot180 = dist4
            Next

            sumMirX += dMirX
            sumMirY += dMirY
            sumIdent += dIdent
            sumRot180 += dRot180
        Next

        Dim n As Double = CDbl(origPts.Count)
        scores.ErrMirX = sumMirX / n
        scores.ErrMirY = sumMirY / n
        scores.ErrIdent = sumIdent / n
        scores.ErrRot180 = sumRot180 / n
        Return scores
    End Function

    Private Sub SyncLargoAnchoProperties(doc As PartDocument, flatPattern As FlatPattern)
        Try
            Dim dims = GetFlatPatternDimensions(doc)
            Dim largoMm As Double = dims.Item1 * 10.0
            Dim anchoMm As Double = dims.Item2 * 10.0
            If largoMm <= 0.1 OrElse anchoMm <= 0.1 Then Return

            Dim userProps = doc.PropertySets.Item("Inventor User Defined Properties")
            UpdateExistingDimensionProp(userProps, "LARGO", largoMm)
            UpdateExistingDimensionProp(userProps, "ANCHO", anchoMm)
        Catch
        End Try
    End Sub

    Private Sub UpdateExistingDimensionProp(userProps As PropertySet, propName As String, valueMm As Double)
        Try
            Dim prop = userProps.Item(propName)
            Dim curVal = prop.Value
            If curVal Is Nothing Then
                prop.Value = $"{Math.Round(valueMm, 0).ToString(CultureInfo.InvariantCulture)} mm"
            ElseIf TypeOf curVal Is Double OrElse TypeOf curVal Is Single OrElse TypeOf curVal Is Integer Then
                prop.Value = Math.Round(valueMm, 1)
            Else
                Dim sCur As String = curVal.ToString().Trim()
                If sCur.EndsWith("mm", StringComparison.OrdinalIgnoreCase) Then
                    prop.Value = $"{CInt(Math.Round(valueMm)).ToString(CultureInfo.InvariantCulture)} mm"
                Else
                    prop.Value = CInt(Math.Round(valueMm)).ToString(CultureInfo.InvariantCulture)
                End If
            End If
        Catch
            ' Si la propiedad no existe en la pieza, no la forzamos
        End Try
    End Sub

    Private Sub SafeUpdatePart(partDoc As PartDocument)
        Try
            partDoc.Update2(True)
        Catch
            Try
                partDoc.Update()
            Catch
            End Try
        End Try
    End Sub

    Public Function GetFlatPatternDimensions(partDoc As PartDocument) As Tuple(Of Double, Double)
        Try
            Dim sheetMetalDef = TryCast(partDoc.ComponentDefinition, SheetMetalComponentDefinition)
            If sheetMetalDef Is Nothing Then Return Tuple.Create(0.0, 0.0)

            Dim flatPattern = sheetMetalDef.FlatPattern
            If flatPattern Is Nothing Then Return Tuple.Create(0.0, 0.0)

            Dim rb = If(flatPattern.Body IsNot Nothing, flatPattern.Body.RangeBox, flatPattern.RangeBox)
            Dim length = Math.Abs(rb.MaxPoint.X - rb.MinPoint.X)
            Dim width = Math.Abs(rb.MaxPoint.Y - rb.MinPoint.Y)

            Return Tuple.Create(length, width)
        Catch
            Return Tuple.Create(0.0, 0.0)
        End Try
    End Function
End Class

Public Enum FlatPatternOrientation
    [Default]
    AlignLongestEdge
    AlignShortestEdge
    FlipHorizontal
    FlipVertical
End Enum
