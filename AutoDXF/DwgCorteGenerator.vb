Imports Inv = Inventor
Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions

''' <summary>
''' Genera un archivo .DWG en Autodesk Inventor con hoja "CORTE",
''' organizando las vistas 1:1 de desarrollo en una tabla matricial por Espesor (filas) y Material (columnas),
''' utilizando el mecanismo exacto de propiedades User Defined Properties (MATERIAL_PLANO y CANTIDAD_USADA)
''' de la regla iLogic sobre cada DrawingViewLabel.
''' </summary>
Public Class DwgCorteGenerator
    Private Const USER_DEFINED_PROPSET_NAME As String = "Inventor User Defined Properties"
    Private Const USER_DEFINED_FORMAT_ID As String = "{D5CDD505-2E9C-101B-9397-08002B2CF9AE}"
    Private Const DESIGN_TRACKING_FORMAT_ID As String = "{32853F0F-3444-11D1-9E93-0060B03C1CA6}"

    Private ReadOnly _inventor As Inv.Application

    Public Sub New(inventor As Inv.Application)
        _inventor = inventor
    End Sub

    Private Class PartLayoutItem
        Public Property Part As SheetMetalPart
        Public Property TargetDocument As Inv.PartDocument
        Public Property IsLeftMirrorView As Boolean
        Public Property UseBacksideOrientation As Boolean
        Public Property SideSuffix As String
        Public Property SideQuantity As Integer
        Public Property MaterialKey As String
        Public Property ThicknessKey As String
        Public Property ThicknessValue As Double
        Public Property WidthCm As Double
        Public Property HeightCm As Double
        Public Property SlotWidthCm As Double
    End Class

    Public Function HasCorteSheet(idwPath As String) As Boolean
        If String.IsNullOrWhiteSpace(idwPath) OrElse Not File.Exists(idwPath) Then Return False
        Dim wasOpen As Boolean = False
        Dim oDrw As Inv.DrawingDocument = OpenDrawingDocumentSilent(idwPath, wasOpen)
        Try
            If oDrw Is Nothing Then Return False
            Return FindSheetByName(oDrw, "CORTE") IsNot Nothing
        Finally
            If Not wasOpen AndAlso oDrw IsNot Nothing Then
                Try
                    oDrw.Close(True)
                Catch
                End Try
            End If
        End Try
    End Function

    Public Sub GenerateCorteDwg(outputDwgPath As String, parts As List(Of SheetMetalPart), Optional projectCode As String = "OT-00000", Optional assemblyQty As Integer = 1)
        If parts Is Nothing OrElse parts.Count = 0 Then
            Throw New InvalidOperationException("No hay piezas seleccionadas para generar el DWG.")
        End If

        Logger.Write($"=== INICIO DwgCorteGenerator (.DWG): {outputDwgPath} ({parts.Count} piezas) ===")

        Dim layout = BuildCorteLayout(parts)

        Dim prevScreenUpdating As Boolean = True
        Try
            prevScreenUpdating = _inventor.ScreenUpdating
            _inventor.ScreenUpdating = False
        Catch
        End Try

        Dim oDrw As Inv.DrawingDocument = Nothing
        Try
            Dim templatePath As String = GetDrawingTemplatePath()
            If Not String.IsNullOrEmpty(templatePath) AndAlso File.Exists(templatePath) Then
                oDrw = DirectCast(_inventor.Documents.Add(Inv.DocumentTypeEnum.kDrawingDocumentObject, templatePath, True), Inv.DrawingDocument)
            Else
                oDrw = DirectCast(_inventor.Documents.Add(Inv.DocumentTypeEnum.kDrawingDocumentObject, "", True), Inv.DrawingDocument)
            End If

            Dim hoja As Inv.Sheet = oDrw.ActiveSheet
            PopulateCorteSheet(oDrw, hoja, "CORTE", layout, projectCode, assemblyQty)

            Dim folder = Path.GetDirectoryName(outputDwgPath)
            If Not String.IsNullOrEmpty(folder) AndAlso Not Directory.Exists(folder) Then
                Directory.CreateDirectory(folder)
            End If

            oDrw.SaveAs(outputDwgPath, False)
            Logger.Write($"=== FIN DwgCorteGenerator (.DWG) con éxito: {outputDwgPath} ===")
        Finally
            Try
                _inventor.ScreenUpdating = prevScreenUpdating
            Catch
            End Try
            Try
                _inventor.ActiveView.Fit()
            Catch
            End Try
        End Try
    End Sub

    Public Sub AppendCorteToIdw(existingIdwPath As String, parts As List(Of SheetMetalPart), Optional projectCode As String = "OT-00000", Optional assemblyQty As Integer = 1, Optional replaceExistingCorte As Boolean = True)
        If String.IsNullOrWhiteSpace(existingIdwPath) OrElse Not File.Exists(existingIdwPath) Then
            Throw New FileNotFoundException("No se encontró el archivo de dibujo .idw seleccionado.", existingIdwPath)
        End If
        If parts Is Nothing OrElse parts.Count = 0 Then
            Throw New InvalidOperationException("No hay piezas seleccionadas para anexar la hoja CORTE.")
        End If

        Logger.Write($"=== INICIO AppendCorteToIdw (.IDW): {existingIdwPath} ({parts.Count} piezas) ===")

        Dim layout = BuildCorteLayout(parts)

        Dim prevScreenUpdating As Boolean = True
        Try
            prevScreenUpdating = _inventor.ScreenUpdating
            _inventor.ScreenUpdating = False
        Catch
        End Try

        Dim wasAlreadyOpen As Boolean = False
        Dim oDrw As Inv.DrawingDocument = Nothing
        Try
            oDrw = OpenDrawingDocumentSilent(existingIdwPath, wasAlreadyOpen)
            If oDrw Is Nothing Then
                Throw New InvalidOperationException($"No se pudo abrir como plano de Inventor: {existingIdwPath}")
            End If

            Dim existingCorte As Inv.Sheet = FindSheetByName(oDrw, "CORTE")
            Dim targetSheet As Inv.Sheet = Nothing
            Dim sheetName As String = "CORTE"

            If existingCorte IsNot Nothing Then
                If replaceExistingCorte Then
                    If oDrw.Sheets.Count > 1 Then
                        Try
                            existingCorte.Delete()
                        Catch
                            ClearSheetContents(existingCorte)
                            targetSheet = existingCorte
                        End Try
                    Else
                        ClearSheetContents(existingCorte)
                        targetSheet = existingCorte
                    End If
                Else
                    sheetName = BuildUniqueSheetName(oDrw, "CORTE")
                End If
            End If

            If targetSheet Is Nothing Then
                targetSheet = oDrw.Sheets.Add(
                    Inv.DrawingSheetSizeEnum.kCustomDrawingSheetSize,
                    Inv.PageOrientationTypeEnum.kLandscapePageOrientation,
                    sheetName,
                    layout.TotalTableWidthCm + layout.OuterMarginCm * 2,
                    layout.TotalTableHeightCm + layout.OuterMarginCm * 2
                )
            End If

            PopulateCorteSheet(oDrw, targetSheet, sheetName, layout, projectCode, assemblyQty)

            oDrw.Save()
            Logger.Write($"=== FIN AppendCorteToIdw con éxito: {existingIdwPath} (Hoja '{sheetName}') ===")
        Finally
            If Not wasAlreadyOpen AndAlso oDrw IsNot Nothing Then
                Try
                    oDrw.Close(True)
                Catch
                End Try
            End If
            Try
                _inventor.ScreenUpdating = prevScreenUpdating
            Catch
            End Try
        End Try
    End Sub

    Private Class CorteLayoutData
        Public Property Items As List(Of PartLayoutItem)
        Public Property Materials As List(Of String)
        Public Property Thicknesses As List(Of Double)
        Public Property ColWidths As Dictionary(Of String, Double)
        Public Property RowHeights As Dictionary(Of Double, Double)
        Public Property TotalTableWidthCm As Double
        Public Property TotalTableHeightCm As Double
        Public Property LeftColWidthCm As Double = 32.0
        Public Property TopRowHeightCm As Double = 30.0
        Public Property CellPadXCm As Double = 12.0
        Public Property CellPadYCm As Double = 9.0
        Public Property PartGapXCm As Double = 16.0
        Public Property LabelGapAboveViewCm As Double = 8.0
        Public Property LabelHeadroomCm As Double = 54.0
        Public Property DimBottomSpaceCm As Double = 10.0
        Public Property DimLeftSpaceCm As Double = 10.0
        Public Property OuterMarginCm As Double = 10.0
    End Class

    Private Function BuildCorteLayout(parts As List(Of SheetMetalPart)) As CorteLayoutData
        ' 1. Preparar User Defined Properties (MATERIAL_PLANO, CANTIDAD_USADA) y medir desarrollos en cm
        Dim items As New List(Of PartLayoutItem)()
        Dim flatGen As New FlatPatternGenerator(_inventor)

        For Each part In parts
            If part.PartDocument Is Nothing Then
                Logger.Write($"  [DWG] Saltando {part.FileName}: sin PartDocument")
                Continue For
            End If

            Dim matKey As String = NormalizeMaterialKey(part)
            Dim thkVal As Double = Math.Round(part.Thickness, 2)
            Dim thkKey As String = FormatThicknessLabel(thkVal)

            If part.Espejado Then
                Dim qtyDer As Integer = If(part.CantidadDerecha > 0, part.CantidadDerecha, Math.Max(1, part.Quantity))
                Dim qtyIzq As Integer = If(part.CantidadIzquierda > 0, part.CantidadIzquierda, qtyDer)

                ' --- Vista DERECHA (normal) ---
                EnsureDocFlatAndProps(flatGen, part.PartDocument, part, qtyDer)
                Dim dimsDer = flatGen.GetFlatPatternDimensions(part.PartDocument)
                Dim wDer As Double = If(dimsDer.Item1 > 0.1, dimsDer.Item1, If(part.FlatPatternLength > 0, part.FlatPatternLength / 10.0, 20.0))
                Dim hDer As Double = If(dimsDer.Item2 > 0.1, dimsDer.Item2, If(part.FlatPatternWidth > 0, part.FlatPatternWidth / 10.0, 15.0))

                items.Add(New PartLayoutItem With {
                    .Part = part,
                    .TargetDocument = part.PartDocument,
                    .IsLeftMirrorView = False,
                    .UseBacksideOrientation = False,
                    .SideSuffix = " (DER)",
                    .SideQuantity = qtyDer,
                    .MaterialKey = matKey,
                    .ThicknessValue = thkVal,
                    .ThicknessKey = thkKey,
                    .WidthCm = wDer,
                    .HeightCm = hDer,
                    .SlotWidthCm = Math.Max(wDer, EstimateLabelWidthCm(part, " (DER)", qtyDer, matKey, 5.0))
                })

                ' --- Vista IZQUIERDA (espejada) ---
                Dim hasSeparateMirrorDoc As Boolean = False
                If part.MirrorPartDocument IsNot Nothing Then
                    Try
                        hasSeparateMirrorDoc = Not String.Equals(part.MirrorPartDocument.FullDocumentName, part.PartDocument.FullDocumentName, StringComparison.OrdinalIgnoreCase)
                    Catch
                        hasSeparateMirrorDoc = (part.MirrorPartDocument IsNot part.PartDocument)
                    End Try
                End If
                Dim mirrorDoc As Inv.PartDocument = If(hasSeparateMirrorDoc, part.MirrorPartDocument, part.PartDocument)

                If hasSeparateMirrorDoc Then
                    EnsureDocFlatAndProps(flatGen, mirrorDoc, part, qtyIzq)
                End If

                Dim dimsIzq = flatGen.GetFlatPatternDimensions(mirrorDoc)
                Dim wIzq As Double = If(dimsIzq.Item1 > 0.1, dimsIzq.Item1, wDer)
                Dim hIzq As Double = If(dimsIzq.Item2 > 0.1, dimsIzq.Item2, hDer)

                items.Add(New PartLayoutItem With {
                    .Part = part,
                    .TargetDocument = mirrorDoc,
                    .IsLeftMirrorView = True,
                    .UseBacksideOrientation = Not hasSeparateMirrorDoc,
                    .SideSuffix = " (IZQ)",
                    .SideQuantity = qtyIzq,
                    .MaterialKey = matKey,
                    .ThicknessValue = thkVal,
                    .ThicknessKey = thkKey,
                    .WidthCm = wIzq,
                    .HeightCm = hIzq,
                    .SlotWidthCm = Math.Max(wIzq, EstimateLabelWidthCm(part, " (IZQ)", qtyIzq, matKey, 5.0))
                })
            Else
                Dim qtyTotal As Integer = Math.Max(1, part.Quantity)
                EnsureDocFlatAndProps(flatGen, part.PartDocument, part, qtyTotal)
                Dim dims = flatGen.GetFlatPatternDimensions(part.PartDocument)
                Dim wCm As Double = If(dims.Item1 > 0.1, dims.Item1, If(part.FlatPatternLength > 0, part.FlatPatternLength / 10.0, 20.0))
                Dim hCm As Double = If(dims.Item2 > 0.1, dims.Item2, If(part.FlatPatternWidth > 0, part.FlatPatternWidth / 10.0, 15.0))

                items.Add(New PartLayoutItem With {
                    .Part = part,
                    .TargetDocument = part.PartDocument,
                    .IsLeftMirrorView = False,
                    .UseBacksideOrientation = False,
                    .SideSuffix = "",
                    .SideQuantity = qtyTotal,
                    .MaterialKey = matKey,
                    .ThicknessValue = thkVal,
                    .ThicknessKey = thkKey,
                    .WidthCm = wCm,
                    .HeightCm = hCm,
                    .SlotWidthCm = Math.Max(wCm, EstimateLabelWidthCm(part, "", qtyTotal, matKey, 5.0))
                })
            End If
        Next

        If items.Count = 0 Then
            Throw New InvalidOperationException("Ninguna pieza válida con PartDocument para generar vistas.")
        End If

        ' 2. Agrupar columnas (Material) y filas (Espesor ordenado ascendente)
        Dim materials As List(Of String) = items.Select(Function(x) x.MaterialKey).Distinct().OrderBy(Function(m) m).ToList()
        Dim thicknesses As List(Of Double) = items.Select(Function(x) x.ThicknessValue).Distinct().OrderBy(Function(t) t).ToList()

        Dim data As New CorteLayoutData() With {
            .Items = items,
            .Materials = materials,
            .Thicknesses = thicknesses
        }

        Const minColWidthCm As Double = 90.0
        Const minRowHeightCm As Double = 92.0

        Dim colWidths As New Dictionary(Of String, Double)()
        For Each mat In materials
            Dim maxCellW As Double = minColWidthCm
            For Each thk In thicknesses
                Dim cellItems = items.Where(Function(x) x.MaterialKey = mat AndAlso x.ThicknessValue = thk).ToList()
                If cellItems.Count > 0 Then
                    Dim neededW = data.CellPadXCm * 2 + data.DimLeftSpaceCm + cellItems.Sum(Function(c) c.SlotWidthCm) + Math.Max(0, cellItems.Count - 1) * (data.PartGapXCm + data.DimLeftSpaceCm)
                    If neededW > maxCellW Then maxCellW = neededW
                End If
            Next
            colWidths(mat) = maxCellW
        Next

        Dim rowHeights As New Dictionary(Of Double, Double)()
        For Each thk In thicknesses
            Dim maxCellH As Double = minRowHeightCm
            For Each mat In materials
                Dim cellItems = items.Where(Function(x) x.MaterialKey = mat AndAlso x.ThicknessValue = thk).ToList()
                If cellItems.Count > 0 Then
                    Dim maxPartH = cellItems.Max(Function(c) c.HeightCm)
                    Dim neededH = data.CellPadYCm * 2 + data.DimBottomSpaceCm + maxPartH + data.LabelHeadroomCm
                    If neededH > maxCellH Then maxCellH = neededH
                End If
            Next
            rowHeights(thk) = maxCellH
        Next

        data.ColWidths = colWidths
        data.RowHeights = rowHeights
        data.TotalTableWidthCm = data.LeftColWidthCm + materials.Sum(Function(m) colWidths(m))
        data.TotalTableHeightCm = data.TopRowHeightCm + thicknesses.Sum(Function(t) rowHeights(t))
        Return data
    End Function

    Private Sub PopulateCorteSheet(
        oDrw As Inv.DrawingDocument,
        hoja As Inv.Sheet,
        sheetName As String,
        layout As CorteLayoutData,
        projectCode As String,
        assemblyQty As Integer)

        Try
            hoja.Activate()
        Catch
        End Try

        hoja.Name = sheetName
        hoja.Size = Inv.DrawingSheetSizeEnum.kCustomDrawingSheetSize
        hoja.Width = layout.TotalTableWidthCm + layout.OuterMarginCm * 2
        hoja.Height = layout.TotalTableHeightCm + layout.OuterMarginCm * 2

        ' Limpiar cajetín y marco estándar en la hoja CORTE para que quede la tabla limpia igual que el plano modelo
        Try
            If hoja.TitleBlock IsNot Nothing Then hoja.TitleBlock.Delete()
        Catch
        End Try
        Try
            If hoja.Border IsNot Nothing Then hoja.Border.Delete()
        Catch
        End Try

        ' Obtener/crear estilos ("CorteStyle" FontSize=5 y "COTAS DE CORTE")
        Dim stylesMgr As Inv.DrawingStylesManager = oDrw.StylesManager
        Dim corteStyle As Inv.TextStyle = EnsureCorteTextStyle(stylesMgr)
        Dim cotasCorteStyle As Inv.DimensionStyle = TryGetDimensionStyle(stylesMgr, "COTAS DE CORTE")

        ' Dibujar grilla de la tabla y encabezados en un DrawingSketch
        Dim tableLeft As Double = layout.OuterMarginCm
        Dim tableTop As Double = layout.OuterMarginCm + layout.TotalTableHeightCm
        DrawMatrixGridAndHeaders(hoja, corteStyle, tableLeft, tableTop, layout.LeftColWidthCm, layout.TopRowHeightCm, layout.Materials, layout.ColWidths, layout.Thicknesses, layout.RowHeights, projectCode, assemblyQty)

        ' Insertar DrawingViews 1:1 en cada celda (Espesor, Material)
        Dim tg = _inventor.TransientGeometry
        Dim currentYTop As Double = tableTop - layout.TopRowHeightCm
        Dim placedLabels As New List(Of Tuple(Of Inv.DrawingView, Inv.Point2d))()

        For Each thk In layout.Thicknesses
            Dim rHeight As Double = layout.RowHeights(thk)
            Dim currentXLeft As Double = tableLeft + layout.LeftColWidthCm

            For Each mat In layout.Materials
                Dim cWidth As Double = layout.ColWidths(mat)
                Dim cellItems = SortCellItems(layout.Items.Where(Function(x) x.MaterialKey = mat AndAlso x.ThicknessValue = thk).ToList())

                If cellItems.Count > 0 Then
                    Dim stepGap As Double = layout.PartGapXCm + layout.DimLeftSpaceCm
                    Dim totalContentW As Double = cellItems.Sum(Function(c) c.SlotWidthCm) + Math.Max(0, cellItems.Count - 1) * stepGap

                    Dim startOffset As Double
                    If totalContentW >= (cWidth - layout.CellPadXCm * 2) * 0.72 Then
                        startOffset = Math.Max(layout.CellPadXCm + layout.DimLeftSpaceCm, (cWidth - totalContentW) / 2.0)
                    Else
                        startOffset = Math.Min(layout.CellPadXCm + layout.DimLeftSpaceCm + 6.0, Math.Max(layout.CellPadXCm, (cWidth - totalContentW) / 2.0))
                    End If

                    Dim cursorX As Double = currentXLeft + startOffset
                    Dim usableBottomY As Double = currentYTop - rHeight + layout.CellPadYCm + layout.DimBottomSpaceCm
                    Dim usableTopY As Double = currentYTop - layout.CellPadYCm - layout.LabelHeadroomCm
                    Dim centerY As Double = (usableBottomY + usableTopY) / 2.0

                    For Each item In cellItems
                        Dim viewCenterX As Double = cursorX + item.SlotWidthCm / 2.0
                        Dim viewCenterY As Double = centerY

                        Dim labelPos = PlaceFlatPatternView(hoja, item, tg.CreatePoint2d(viewCenterX, viewCenterY), corteStyle, cotasCorteStyle, layout.LabelGapAboveViewCm)
                        If labelPos IsNot Nothing Then
                            placedLabels.Add(labelPos)
                        End If
                        cursorX += item.SlotWidthCm + stepGap
                    Next
                End If

                currentXLeft += cWidth
            Next

            currentYTop -= rHeight
        Next

        ' Actualizar el plano y reafirmar las posiciones de los labels arriba de cada vista sin encimarse
        Dim fontCm As Double = If(corteStyle IsNot Nothing AndAlso corteStyle.FontSize > 0, corteStyle.FontSize, 5.0)
        Dim fullTextBlockCm As Double = 5.0 * fontCm * 1.65

        Try
            oDrw.Update()
            For Each lp In placedLabels
                Try
                    Dim v = lp.Item1
                    v.Label.Position = tg.CreatePoint2d(v.Center.X, v.Top + layout.LabelGapAboveViewCm + fullTextBlockCm)
                Catch
                End Try
            Next
            oDrw.Update()
        Catch
        End Try
    End Sub

    Private Function OpenDrawingDocumentSilent(filePath As String, ByRef wasAlreadyOpen As Boolean) As Inv.DrawingDocument
        wasAlreadyOpen = False
        Dim targetFull As String = Path.GetFullPath(filePath)
        For Each doc As Inv.Document In _inventor.Documents
            Try
                If doc.DocumentType = Inv.DocumentTypeEnum.kDrawingDocumentObject AndAlso
                   Not String.IsNullOrWhiteSpace(doc.FullFileName) AndAlso
                   String.Equals(Path.GetFullPath(doc.FullFileName), targetFull, StringComparison.OrdinalIgnoreCase) Then
                    wasAlreadyOpen = True
                    Return DirectCast(doc, Inv.DrawingDocument)
                End If
            Catch
            End Try
        Next

        Dim opened = _inventor.Documents.Open(targetFull, False)
        If opened IsNot Nothing AndAlso opened.DocumentType = Inv.DocumentTypeEnum.kDrawingDocumentObject Then
            Return DirectCast(opened, Inv.DrawingDocument)
        End If
        Return Nothing
    End Function

    Private Shared Function FindSheetByName(oDrw As Inv.DrawingDocument, targetName As String) As Inv.Sheet
        For Each s As Inv.Sheet In oDrw.Sheets
            Try
                Dim cleanName = If(s.Name, "").Split(":"c)(0).Trim()
                If String.Equals(If(s.Name, "").Trim(), targetName, StringComparison.OrdinalIgnoreCase) OrElse
                   String.Equals(cleanName, targetName, StringComparison.OrdinalIgnoreCase) Then
                    Return s
                End If
            Catch
            End Try
        Next
        Return Nothing
    End Function

    Private Shared Function BuildUniqueSheetName(oDrw As Inv.DrawingDocument, baseName As String) As String
        If FindSheetByName(oDrw, baseName) Is Nothing Then Return baseName
        Dim idx As Integer = 2
        While FindSheetByName(oDrw, $"{baseName} ({idx})") IsNot Nothing
            idx += 1
        End While
        Return $"{baseName} ({idx})"
    End Function

    Private Shared Sub ClearSheetContents(hoja As Inv.Sheet)
        For i As Integer = hoja.DrawingViews.Count To 1 Step -1
            Try
                hoja.DrawingViews.Item(i).Delete()
            Catch
            End Try
        Next
        For i As Integer = hoja.DrawingDimensions.Count To 1 Step -1
            Try
                hoja.DrawingDimensions.Item(i).Delete()
            Catch
            End Try
        Next
        For i As Integer = hoja.DrawingNotes.Count To 1 Step -1
            Try
                hoja.DrawingNotes.Item(i).Delete()
            Catch
            End Try
        Next
        For i As Integer = hoja.Sketches.Count To 1 Step -1
            Try
                hoja.Sketches.Item(i).Delete()
            Catch
            End Try
        Next
    End Sub

    Private Enum ExtremeSide
        Left
        Right
        Bottom
        Top
    End Enum

    Private Function PlaceFlatPatternView(
        hoja As Inv.Sheet,
        item As PartLayoutItem,
        pos As Inv.Point2d,
        corteStyle As Inv.TextStyle,
        cotasCorteStyle As Inv.DimensionStyle,
        labelGapAboveViewCm As Double) As Tuple(Of Inv.DrawingView, Inv.Point2d)

        Try
            Dim oOptions As Inv.NameValueMap = _inventor.TransientObjects.CreateNameValueMap()
            Dim smDef = TryCast(item.TargetDocument.ComponentDefinition, Inv.SheetMetalComponentDefinition)
            Dim hasFlat As Boolean = (smDef IsNot Nothing AndAlso smDef.HasFlatPattern)
            If hasFlat Then
                oOptions.Add("SheetMetalFoldedModel", False)
            End If

            Dim orientation As Inv.ViewOrientationTypeEnum
            If item.UseBacksideOrientation Then
                orientation = If(hasFlat, Inv.ViewOrientationTypeEnum.kFlatBacksideViewOrientation, Inv.ViewOrientationTypeEnum.kBackViewOrientation)
            Else
                orientation = Inv.ViewOrientationTypeEnum.kDefaultViewOrientation
            End If

            Dim oView As Inv.DrawingView = Nothing
            Try
                oView = hoja.DrawingViews.AddBaseView(
                    DirectCast(item.TargetDocument, Inv._Document),
                    pos,
                    1.0,
                    orientation,
                    Inv.DrawingViewStyleEnum.kHiddenLineRemovedDrawingViewStyle,
                    Nothing,
                    Nothing,
                    oOptions
                )
            Catch
                oView = hoja.DrawingViews.AddBaseView(
                    DirectCast(item.TargetDocument, Inv._Document),
                    pos,
                    1.0,
                    If(item.UseBacksideOrientation, Inv.ViewOrientationTypeEnum.kBackViewOrientation, Inv.ViewOrientationTypeEnum.kDefaultViewOrientation),
                    Inv.DrawingViewStyleEnum.kHiddenLineRemovedDrawingViewStyle,
                    Nothing,
                    Nothing,
                    oOptions
                )
            End Try

            ' Verificar escala 1:1 (igual que la regla iLogic)
            If Math.Round(oView.Scale, 3) <> 1.0 Then
                oView.Scale = 1.0
            End If

            ' Aplicar CorteStyle y el mecanismo exacto de la regla iLogic sobre oView.Label
            Dim oLbl As Inv.DrawingViewLabel = oView.Label
            If corteStyle IsNot Nothing Then
                oLbl.TextStyle = corteStyle
            End If

            ' Formato de 5 líneas igual al plano de referencia:
            ' 1) Part Number (Nº DE PIEZA) + (DER)/(IZQ) si es espejada
            ' 2) Stock Number (NUMERO DE ALMACENAMIENTO)
            ' 3) 1 : 1 (<DrawingViewScale/>)
            ' 4) MATERIAL_PLANO (User Defined Properties)
            ' 5) CANT: CANTIDAD_USADA (User Defined Properties)
            Dim sPartNum As String = $"<Property Document='model' PropertySet='Design Tracking Properties' Property='Part Number' FormatID='{DESIGN_TRACKING_FORMAT_ID}'>Part Number</Property>" & item.SideSuffix
            Dim sStockNum As String = $"<Property Document='model' PropertySet='Design Tracking Properties' Property='Stock Number' FormatID='{DESIGN_TRACKING_FORMAT_ID}'>Stock Number</Property>"
            Dim sMat As String = $"<Property Document='model' PropertySet='User Defined Properties' Property='MATERIAL_PLANO' FormatID='{USER_DEFINED_FORMAT_ID}'>MATERIAL_PLANO</Property>"
            Dim sCantLine As String
            If item.UseBacksideOrientation AndAlso item.SideQuantity <> item.Part.CantidadDerecha Then
                sCantLine = $"CANT: {item.SideQuantity}"
            Else
                sCantLine = $"CANT: <Property Document='model' PropertySet='User Defined Properties' Property='CANTIDAD_USADA' FormatID='{USER_DEFINED_FORMAT_ID}'>CANTIDAD_USADA</Property>"
            End If

            oLbl.FormattedText = sPartNum & vbLf &
                                 sStockNum & vbLf &
                                 "<DrawingViewScale/>" & vbLf &
                                 sMat & vbLf &
                                 sCantLine

            oView.ShowLabel = True

            Try
                oLbl.ConstrainToBorder = False
            Catch
            End Try

            Try
                oLbl.HorizontalJustification = Inv.HorizontalTextAlignmentEnum.kAlignTextCenter
            Catch
            End Try

            ' DrawingViewLabel.Position se ancla al borde SUPERIOR-CENTRO del bloque (5 líneas a ~5 cm c/u crecen hacia abajo ~41 cm)
            Dim fontCm As Double = If(corteStyle IsNot Nothing AndAlso corteStyle.FontSize > 0, corteStyle.FontSize, 5.0)
            Dim fullTextBlockCm As Double = 5.0 * fontCm * 1.65
            Dim targetPos = _inventor.TransientGeometry.CreatePoint2d(oView.Center.X, oView.Top + labelGapAboveViewCm + fullTextBlockCm)

            Try
                oLbl.Position = targetPos
            Catch exPos As Exception
                Logger.Write($"  [DWG] No se pudo posicionar label en {item.Part.FileName}: {exPos.Message}")
            End Try

            ' Agregar cotas generales exteriores en estilo COTAS DE CORTE
            AddOverallViewDimensions(hoja, oView, cotasCorteStyle)

            Return Tuple.Create(oView, targetPos)
        Catch ex As Exception
            Logger.Write($"  [DWG] Error creando vista para {item.Part.FileName}: {ex.Message}")
            Return Nothing
        End Try
    End Function

    Private Sub AddOverallViewDimensions(hoja As Inv.Sheet, oView As Inv.DrawingView, cotasCorteStyle As Inv.DimensionStyle)
        Try
            Dim leftCurve As Inv.DrawingCurve = Nothing
            Dim rightCurve As Inv.DrawingCurve = Nothing
            Dim bottomCurve As Inv.DrawingCurve = Nothing
            Dim topCurve As Inv.DrawingCurve = Nothing

            Dim minX As Double = Double.MaxValue
            Dim maxX As Double = Double.MinValue
            Dim minY As Double = Double.MaxValue
            Dim maxY As Double = Double.MinValue

            Const tieTol As Double = 0.002

            For Each curve As Inv.DrawingCurve In oView.DrawingCurves
                Try
                    If curve.Evaluator2D Is Nothing Then Continue For
                    Dim box As Inv.Box2d = curve.Evaluator2D.RangeBox
                    If box Is Nothing Then Continue For

                    Dim cxMin = box.MinPoint.X
                    Dim cxMax = box.MaxPoint.X
                    Dim cyMin = box.MinPoint.Y
                    Dim cyMax = box.MaxPoint.Y
                    Dim isLine As Boolean = (curve.CurveType = Inv.CurveTypeEnum.kLineSegmentCurve)

                    If cxMin < minX - tieTol OrElse (Math.Abs(cxMin - minX) <= tieTol AndAlso isLine AndAlso (leftCurve Is Nothing OrElse leftCurve.CurveType <> Inv.CurveTypeEnum.kLineSegmentCurve)) Then
                        minX = cxMin
                        leftCurve = curve
                    End If

                    If cxMax > maxX + tieTol OrElse (Math.Abs(cxMax - maxX) <= tieTol AndAlso isLine AndAlso (rightCurve Is Nothing OrElse rightCurve.CurveType <> Inv.CurveTypeEnum.kLineSegmentCurve)) Then
                        maxX = cxMax
                        rightCurve = curve
                    End If

                    If cyMin < minY - tieTol OrElse (Math.Abs(cyMin - minY) <= tieTol AndAlso isLine AndAlso (bottomCurve Is Nothing OrElse bottomCurve.CurveType <> Inv.CurveTypeEnum.kLineSegmentCurve)) Then
                        minY = cyMin
                        bottomCurve = curve
                    End If

                    If cyMax > maxY + tieTol OrElse (Math.Abs(cyMax - maxY) <= tieTol AndAlso isLine AndAlso (topCurve Is Nothing OrElse topCurve.CurveType <> Inv.CurveTypeEnum.kLineSegmentCurve)) Then
                        maxY = cyMax
                        topCurve = curve
                    End If
                Catch
                End Try
            Next

            Dim tg = _inventor.TransientGeometry
            Dim genDims = hoja.DrawingDimensions.GeneralDimensions

            ' Si es un círculo completo (ej: brida), acotar diámetro
            If leftCurve IsNot Nothing AndAlso leftCurve Is rightCurve AndAlso leftCurve.CurveType = Inv.CurveTypeEnum.kCircleCurve Then
                Dim intentD = hoja.CreateGeometryIntent(leftCurve)
                Dim dimDia = genDims.AddDiameter(tg.CreatePoint2d(oView.Center.X + oView.Width * 0.4, oView.Center.Y + oView.Height * 0.4), intentD)
                If cotasCorteStyle IsNot Nothing Then dimDia.Style = cotasCorteStyle
                Return
            End If

            If leftCurve IsNot Nothing AndAlso rightCurve IsNot Nothing AndAlso leftCurve IsNot rightCurve Then
                Dim i1 = CreateExtremeIntent(hoja, leftCurve, ExtremeSide.Left, minX)
                Dim i2 = CreateExtremeIntent(hoja, rightCurve, ExtremeSide.Right, maxX)
                If i1 IsNot Nothing AndAlso i2 IsNot Nothing Then
                    Dim dimW = genDims.AddLinear(tg.CreatePoint2d(oView.Center.X, minY - 5.0), i1, i2, Inv.DimensionTypeEnum.kHorizontalDimensionType)
                    If cotasCorteStyle IsNot Nothing Then dimW.Style = cotasCorteStyle
                End If
            End If

            If bottomCurve IsNot Nothing AndAlso topCurve IsNot Nothing AndAlso bottomCurve IsNot topCurve Then
                Dim i1 = CreateExtremeIntent(hoja, bottomCurve, ExtremeSide.Bottom, minY)
                Dim i2 = CreateExtremeIntent(hoja, topCurve, ExtremeSide.Top, maxY)
                If i1 IsNot Nothing AndAlso i2 IsNot Nothing Then
                    Dim dimH = genDims.AddLinear(tg.CreatePoint2d(minX - 5.0, oView.Center.Y), i1, i2, Inv.DimensionTypeEnum.kVerticalDimensionType)
                    If cotasCorteStyle IsNot Nothing Then dimH.Style = cotasCorteStyle
                End If
            End If
        Catch
        End Try
    End Sub

    Private Function CreateExtremeIntent(hoja As Inv.Sheet, curve As Inv.DrawingCurve, side As ExtremeSide, extremeCoord As Double) As Inv.GeometryIntent
        Const eps As Double = 0.005
        Try
            If curve.CurveType = Inv.CurveTypeEnum.kCircleCurve Then
                Select Case side
                    Case ExtremeSide.Left : Return hoja.CreateGeometryIntent(curve, Inv.PointIntentEnum.kCircularLeftPointIntent)
                    Case ExtremeSide.Right : Return hoja.CreateGeometryIntent(curve, Inv.PointIntentEnum.kCircularRightPointIntent)
                    Case ExtremeSide.Bottom : Return hoja.CreateGeometryIntent(curve, Inv.PointIntentEnum.kCircularBottomPointIntent)
                    Case ExtremeSide.Top : Return hoja.CreateGeometryIntent(curve, Inv.PointIntentEnum.kCircularTopPointIntent)
                End Select
            End If

            ' Verificar StartPoint / EndPoint para rectas inclinadas, chaflanes y arcos de esquina
            Dim sp As Inv.Point2d = Nothing
            Dim ep As Inv.Point2d = Nothing
            Try
                sp = curve.StartPoint
                ep = curve.EndPoint
            Catch
            End Try

            If sp IsNot Nothing AndAlso ep IsNot Nothing Then
                Dim spMatches As Boolean = False
                Dim epMatches As Boolean = False

                Select Case side
                    Case ExtremeSide.Left, ExtremeSide.Right
                        spMatches = Math.Abs(sp.X - extremeCoord) <= eps
                        epMatches = Math.Abs(ep.X - extremeCoord) <= eps
                    Case ExtremeSide.Bottom, ExtremeSide.Top
                        spMatches = Math.Abs(sp.Y - extremeCoord) <= eps
                        epMatches = Math.Abs(ep.Y - extremeCoord) <= eps
                End Select

                If curve.CurveType = Inv.CurveTypeEnum.kLineSegmentCurve Then
                    If spMatches AndAlso epMatches Then
                        Return hoja.CreateGeometryIntent(curve, Inv.PointIntentEnum.kMidPointIntent)
                    ElseIf spMatches Then
                        Return hoja.CreateGeometryIntent(curve, Inv.PointIntentEnum.kStartPointIntent)
                    ElseIf epMatches Then
                        Return hoja.CreateGeometryIntent(curve, Inv.PointIntentEnum.kEndPointIntent)
                    End If
                End If

                If curve.CurveType = Inv.CurveTypeEnum.kCircularArcCurve Then
                    ' Si el cuadrante está dentro del arco, usarlo; si es un arco de esquina, StartPoint o EndPoint suele tocar el extremo
                    Try
                        Select Case side
                            Case ExtremeSide.Left : If Not spMatches AndAlso Not epMatches Then Return hoja.CreateGeometryIntent(curve, Inv.PointIntentEnum.kCircularLeftPointIntent)
                            Case ExtremeSide.Right : If Not spMatches AndAlso Not epMatches Then Return hoja.CreateGeometryIntent(curve, Inv.PointIntentEnum.kCircularRightPointIntent)
                            Case ExtremeSide.Bottom : If Not spMatches AndAlso Not epMatches Then Return hoja.CreateGeometryIntent(curve, Inv.PointIntentEnum.kCircularBottomPointIntent)
                            Case ExtremeSide.Top : If Not spMatches AndAlso Not epMatches Then Return hoja.CreateGeometryIntent(curve, Inv.PointIntentEnum.kCircularTopPointIntent)
                        End Select
                    Catch
                    End Try

                    If spMatches Then Return hoja.CreateGeometryIntent(curve, Inv.PointIntentEnum.kStartPointIntent)
                    If epMatches Then Return hoja.CreateGeometryIntent(curve, Inv.PointIntentEnum.kEndPointIntent)

                    ' Fallback al cuadrante si Start/End no coincidieron
                    Try
                        Select Case side
                            Case ExtremeSide.Left : Return hoja.CreateGeometryIntent(curve, Inv.PointIntentEnum.kCircularLeftPointIntent)
                            Case ExtremeSide.Right : Return hoja.CreateGeometryIntent(curve, Inv.PointIntentEnum.kCircularRightPointIntent)
                            Case ExtremeSide.Bottom : Return hoja.CreateGeometryIntent(curve, Inv.PointIntentEnum.kCircularBottomPointIntent)
                            Case ExtremeSide.Top : Return hoja.CreateGeometryIntent(curve, Inv.PointIntentEnum.kCircularTopPointIntent)
                        End Select
                    Catch
                    End Try
                End If

                If spMatches Then Return hoja.CreateGeometryIntent(curve, Inv.PointIntentEnum.kStartPointIntent)
                If epMatches Then Return hoja.CreateGeometryIntent(curve, Inv.PointIntentEnum.kEndPointIntent)
            End If

            Return hoja.CreateGeometryIntent(curve, Inv.PointIntentEnum.kMidPointIntent)
        Catch
            Try
                Return hoja.CreateGeometryIntent(curve)
            Catch
                Return Nothing
            End Try
        End Try
    End Function

    Private Sub DrawMatrixGridAndHeaders(
        hoja As Inv.Sheet,
        corteStyle As Inv.TextStyle,
        tableLeft As Double,
        tableTop As Double,
        leftColWidthCm As Double,
        topRowHeightCm As Double,
        materials As List(Of String),
        colWidths As Dictionary(Of String, Double),
        thicknesses As List(Of Double),
        rowHeights As Dictionary(Of Double, Double),
        projectCode As String,
        assemblyQty As Integer)

        Dim totalW As Double = leftColWidthCm + materials.Sum(Function(m) colWidths(m))
        Dim totalH As Double = topRowHeightCm + thicknesses.Sum(Function(t) rowHeights(t))

        Dim sketch As Inv.DrawingSketch = hoja.Sketches.Add()
        sketch.Edit()
        Try
            Dim tg = _inventor.TransientGeometry
            Dim lines = sketch.SketchLines
            Const gridLineWeightCm As Double = 0.12

            ' Líneas horizontales
            Dim yCursor As Double = tableTop
            AddGridLine(lines, tg.CreatePoint2d(tableLeft, yCursor), tg.CreatePoint2d(tableLeft + totalW, yCursor), gridLineWeightCm)
            yCursor -= topRowHeightCm
            AddGridLine(lines, tg.CreatePoint2d(tableLeft, yCursor), tg.CreatePoint2d(tableLeft + totalW, yCursor), gridLineWeightCm)

            For Each thk In thicknesses
                yCursor -= rowHeights(thk)
                AddGridLine(lines, tg.CreatePoint2d(tableLeft, yCursor), tg.CreatePoint2d(tableLeft + totalW, yCursor), gridLineWeightCm)
            Next

            ' Líneas verticales
            Dim xCursor As Double = tableLeft
            AddGridLine(lines, tg.CreatePoint2d(xCursor, tableTop), tg.CreatePoint2d(xCursor, tableTop - totalH), gridLineWeightCm)
            xCursor += leftColWidthCm
            AddGridLine(lines, tg.CreatePoint2d(xCursor, tableTop), tg.CreatePoint2d(xCursor, tableTop - totalH), gridLineWeightCm)

            For Each mat In materials
                xCursor += colWidths(mat)
                AddGridLine(lines, tg.CreatePoint2d(xCursor, tableTop), tg.CreatePoint2d(xCursor, tableTop - totalH), gridLineWeightCm)
            Next

            ' Textos de encabezados
            Dim boxes = sketch.TextBoxes

            ' Celda superior izquierda (OT / CANT)
            Dim tbCorner = boxes.AddFitted(tg.CreatePoint2d(tableLeft + leftColWidthCm / 2.0, tableTop - topRowHeightCm / 2.0), $"{projectCode}{vbLf}CANT: {assemblyQty}")
            ApplyTextBoxCenter(tbCorner, corteStyle)

            ' Encabezados de Material
            Dim xMat As Double = tableLeft + leftColWidthCm
            For Each mat In materials
                Dim w = colWidths(mat)
                Dim tbMat = boxes.AddFitted(tg.CreatePoint2d(xMat + w / 2.0, tableTop - topRowHeightCm / 2.0), $"MATERIAL: {mat}")
                ApplyTextBoxCenter(tbMat, corteStyle)
                xMat += w
            Next

            ' Encabezados de Espesor
            Dim yThk As Double = tableTop - topRowHeightCm
            For Each thk In thicknesses
                Dim h = rowHeights(thk)
                Dim tbThk = boxes.AddFitted(tg.CreatePoint2d(tableLeft + leftColWidthCm / 2.0, yThk - h / 2.0), FormatThicknessLabel(thk))
                ApplyTextBoxCenter(tbThk, corteStyle)
                yThk -= h
            Next
        Finally
            sketch.ExitEdit()
        End Try
    End Sub

    Private Sub AddGridLine(lines As Inv.SketchLines, p1 As Inv.Point2d, p2 As Inv.Point2d, lineWeightCm As Double)
        Dim sl = lines.AddByTwoPoints(p1, p2)
        Try
            sl.OverrideLineWeight = lineWeightCm
        Catch
        End Try
    End Sub

    Private Sub ApplyTextBoxCenter(tb As Inv.TextBox, corteStyle As Inv.TextStyle)
        Try
            If corteStyle IsNot Nothing Then tb.Style = corteStyle
            tb.HorizontalJustification = Inv.HorizontalTextAlignmentEnum.kAlignTextCenter
            tb.VerticalJustification = Inv.VerticalTextAlignmentEnum.kAlignTextMiddle
        Catch
        End Try
    End Sub

    Private Sub EnsureDocFlatAndProps(flatGen As FlatPatternGenerator, doc As Inv.PartDocument, part As SheetMetalPart, cantUsada As Integer)
        If doc Is Nothing Then Return
        Try
            Dim userProps = doc.PropertySets.Item(USER_DEFINED_PROPSET_NAME)
            Dim rawMatPlano As String = If(String.IsNullOrWhiteSpace(part.MaterialPlano), part.Material, part.MaterialPlano)
            Dim matPlano As String = Regex.Replace(If(rawMatPlano, "").Trim(), "^\d+\s*:\s*", "")

            SetOrUpdateUserProp(userProps, "MATERIAL_PLANO", matPlano)
            SetOrUpdateUserProp(userProps, "CANTIDAD_USADA", cantUsada.ToString(CultureInfo.InvariantCulture))
        Catch ex As Exception
            Logger.Write($"  [DWG] No se pudieron actualizar User Defined Properties en {doc.DisplayName}: {ex.Message}")
        End Try

        Dim smDef = TryCast(doc.ComponentDefinition, Inv.SheetMetalComponentDefinition)
        If smDef IsNot Nothing AndAlso Not smDef.HasFlatPattern Then
            Try
                flatGen.GetOrCreateFlatPattern(doc)
            Catch ex As Exception
                Logger.Write($"  [DWG] Advertencia flat pattern {doc.DisplayName}: {ex.Message}")
            End Try
        End If
    End Sub

    Private Sub SetOrUpdateUserProp(userProps As Inv.PropertySet, propName As String, value As String)
        Try
            Dim prop = userProps.Item(propName)
            Dim cur As String = If(prop.Value IsNot Nothing, prop.Value.ToString(), "")
            If Not String.Equals(cur, value, StringComparison.Ordinal) Then
                prop.Value = value
            End If
        Catch
            userProps.Add(value, propName)
        End Try
    End Sub

    Private Function EnsureCorteTextStyle(stylesMgr As Inv.DrawingStylesManager) As Inv.TextStyle
        Const estiloNombre As String = "CorteStyle"
        Try
            Return stylesMgr.TextStyles.Item(estiloNombre)
        Catch
        End Try

        Try
            Dim baseStyle As Inv.TextStyle = Nothing
            For Each candidateName In New String() {"Texto de identificador 3.5(ISO)", "Label Text (ISO)", "Note Text (ISO)"}
                Try
                    baseStyle = stylesMgr.TextStyles.Item(candidateName)
                    Exit For
                Catch
                End Try
            Next
            If baseStyle Is Nothing Then
                baseStyle = stylesMgr.TextStyles.Item(1)
            End If

            Dim corteStyle = DirectCast(baseStyle.Copy(estiloNombre), Inv.TextStyle)
            corteStyle.FontSize = 5.0
            Return corteStyle
        Catch
            Return Nothing
        End Try
    End Function

    Private Function TryGetDimensionStyle(stylesMgr As Inv.DrawingStylesManager, styleName As String) As Inv.DimensionStyle
        Try
            Return stylesMgr.DimensionStyles.Item(styleName)
        Catch
            Return Nothing
        End Try
    End Function

    Private Function GetDrawingTemplatePath() As String
        Try
            Dim templatesDir = _inventor.FileLocations.TemplatesPath
            For Each relPath In New String() {"Metric\ISO.dwg", "Metric\DIN.dwg", "Standard.dwg"}
                Dim candidate = Path.Combine(templatesDir, relPath)
                If File.Exists(candidate) Then Return candidate
            Next
        Catch
        End Try
        Return ""
    End Function

    ''' <summary>
    ''' Agrupa columnas por material base (ej: "CHAPA 4 mm AISI 304 2B" -> "AISI 304", "AISI 304" -> "AISI 304", "APM - AZUL" -> "APM").
    ''' </summary>
    Private Shared Function NormalizeMaterialKey(part As SheetMetalPart) As String
        Dim raw As String = If(Not String.IsNullOrWhiteSpace(part.Material), part.Material, part.MaterialPlano)
        If String.IsNullOrWhiteSpace(raw) Then Return "SIN MATERIAL"

        Dim upper As String = raw.Trim().ToUpperInvariant()

        ' Quitar prefijos numéricos de biblioteca de Inventor (ej: "1:AISI 304" -> "AISI 304")
        upper = Regex.Replace(upper, "^\d+\s*:\s*", "")

        ' Si el material trae prefijos de chapa/plancha o sufijos de terminación (ej: 2B, BA, - AZUL), normalizar
        upper = Regex.Replace(upper, "^(CHAPA|PLANCHA)\s+\d+(?:[\.,]\d+)?\s*MM\s+", "")
        upper = Regex.Replace(upper, "\s+(2B|BA|NO\.?\s*4|SATINADO)\b", "")
        upper = Regex.Replace(upper, "\s*-\s*(AZUL|NEGRO|BLANCO|NATURAL)$", "")
        upper = upper.Trim()

        Return If(String.IsNullOrEmpty(upper), "SIN MATERIAL", upper)
    End Function

    Private Shared Function EstimateLabelWidthCm(part As SheetMetalPart, sideSuffix As String, sideQty As Integer, matKey As String, fontCm As Double) As Double
        Dim line1 As String = (If(part.PartNumber, "") & If(sideSuffix, "")).Trim()
        Dim line2 As String = If(part.StockNumber, "").Trim()
        Dim line3 As String = "1 : 1"
        Dim rawMat As String = If(String.IsNullOrWhiteSpace(part.MaterialPlano), matKey, part.MaterialPlano)
        Dim line4 As String = Regex.Replace(If(rawMat, "").Trim(), "^\d+\s*:\s*", "")
        Dim line5 As String = $"CANT: {sideQty}"

        Dim maxChars As Integer = Math.Max(line1.Length, Math.Max(line2.Length, Math.Max(line3.Length, Math.Max(line4.Length, line5.Length))))
        Return maxChars * (fontCm * 0.72) + 4.0
    End Function

    Private Shared Function SortCellItems(cellItems As List(Of PartLayoutItem)) As List(Of PartLayoutItem)
        Dim sorted As New List(Of PartLayoutItem)(cellItems)
        sorted.Sort(Function(a, b)
                        Dim codeA As String = If(Not String.IsNullOrWhiteSpace(a.Part.StockNumber), a.Part.StockNumber.Trim(), If(a.Part.PartNumber, "").Trim())
                        Dim codeB As String = If(Not String.IsNullOrWhiteSpace(b.Part.StockNumber), b.Part.StockNumber.Trim(), If(b.Part.PartNumber, "").Trim())
                        Dim cmp As Integer = CompareNaturalStrings(codeA, codeB)
                        If cmp <> 0 Then Return cmp

                        cmp = CompareNaturalStrings(If(a.Part.PartNumber, "").Trim(), If(b.Part.PartNumber, "").Trim())
                        If cmp <> 0 Then Return cmp

                        Return a.IsLeftMirrorView.CompareTo(b.IsLeftMirrorView)
                    End Function)
        Return sorted
    End Function

    Private Shared Function CompareNaturalStrings(a As String, b As String) As Integer
        Dim sA As String = If(a, "").Trim()
        Dim sB As String = If(b, "").Trim()
        If String.Equals(sA, sB, StringComparison.OrdinalIgnoreCase) Then Return 0

        Dim tokensA = Regex.Matches(sA, "\d+|\D+")
        Dim tokensB = Regex.Matches(sB, "\d+|\D+")
        Dim count As Integer = Math.Min(tokensA.Count, tokensB.Count)

        For i As Integer = 0 To count - 1
            Dim tA As String = tokensA(i).Value
            Dim tB As String = tokensB(i).Value

            Dim numA As Long
            Dim numB As Long
            Dim isNumA As Boolean = Long.TryParse(tA, NumberStyles.Integer, CultureInfo.InvariantCulture, numA)
            Dim isNumB As Boolean = Long.TryParse(tB, NumberStyles.Integer, CultureInfo.InvariantCulture, numB)

            Dim cmp As Integer
            If isNumA AndAlso isNumB Then
                cmp = numA.CompareTo(numB)
                If cmp = 0 Then cmp = tA.Length.CompareTo(tB.Length)
            Else
                cmp = String.Compare(tA, tB, StringComparison.OrdinalIgnoreCase)
            End If

            If cmp <> 0 Then Return cmp
        Next

        Return tokensA.Count.CompareTo(tokensB.Count)
    End Function

    Private Shared Function FormatThicknessLabel(thk As Double) As String
        If Math.Abs(thk - Math.Round(thk)) < 0.01 Then
            Return $"{CInt(Math.Round(thk))}mm"
        End If
        Return $"{thk.ToString("0.##", CultureInfo.InvariantCulture)}mm"
    End Function
End Class
