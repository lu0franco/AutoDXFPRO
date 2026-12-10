Imports Inv = Inventor
Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions

Public Enum IdwMissingAction
    KeepExcluded = 0
    IncludeInIdw = 1
    ExcludeFromAssembly = 2
End Enum

Public Class IdwPartComparisonItem
    Public Property Part As SheetMetalPart
    Public Property StockNumber As String
    Public Property PartNumber As String
    Public Property Description As String
    Public Property Material As String
    Public Property Thickness As Double
    Public Property Quantity As Integer
    Public Property IsPresentInIndividualSheet As Boolean
    Public Property FoundSheetName As String = ""
    Public Property FoundInAssemblyOrOtherSheet As String = ""
    Public Property Action As IdwMissingAction = IdwMissingAction.KeepExcluded

    Public ReadOnly Property StatusText As String
        Get
            If IsPresentInIndividualSheet Then
                Return $"Incluida ({FoundSheetName})"
            ElseIf Not String.IsNullOrWhiteSpace(FoundInAssemblyOrOtherSheet) Then
                Return $"FALTA hoja individual (solo en {FoundInAssemblyOrOtherSheet})"
            Else
                Return "FALTA en dibujo"
            End If
        End Get
    End Property

    Public Property ActionLabel As String
        Get
            If IsPresentInIndividualSheet Then Return "Ya incluida"
            Select Case Action
                Case IdwMissingAction.IncludeInIdw : Return "Incluir en dibujo (Plantilla Legal)"
                Case IdwMissingAction.ExcludeFromAssembly : Return "Excluir también del ensamblaje (Desactivar)"
                Case Else : Return "Mantener excluida"
            End Select
        End Get
        Set(value As String)
            If IsPresentInIndividualSheet Then Return
            Select Case If(value, "").Trim()
                Case "Incluir en dibujo (Plantilla Legal)"
                    Action = IdwMissingAction.IncludeInIdw
                Case "Excluir también del ensamblaje (Desactivar)"
                    Action = IdwMissingAction.ExcludeFromAssembly
                Case Else
                    Action = IdwMissingAction.KeepExcluded
            End Select
        End Set
    End Property
End Class

Public Class IdwAnalysisResult
    Public Property IdwPath As String
    Public Property TotalSheetsAnalyzed As Integer
    Public Property IndividualSheetsCount As Integer
    Public Property Items As New List(Of IdwPartComparisonItem)()

    Public ReadOnly Property MissingCount As Integer
        Get
            Return Items.Where(Function(x) Not x.IsPresentInIndividualSheet).Count()
        End Get
    End Property

    Public ReadOnly Property IncludedCount As Integer
        Get
            Return Items.Where(Function(x) x.IsPresentInIndividualSheet).Count()
        End Get
    End Property
End Class

Public Class IdwApplyResult
    Public Property SheetsCreated As Integer
    Public Property ComponentsSuppressed As Integer
    Public Property SuppressedParts As New List(Of SheetMetalPart)()
    Public Property SummaryMessage As String = ""
End Class

Public Class IdwDrawingService
    Private Const USER_DEFINED_PROPSET_NAME As String = "Inventor User Defined Properties"
    Private ReadOnly _inventor As Inv.Application

    Public Sub New(inventor As Inv.Application)
        _inventor = inventor
    End Sub

    Public Function AnalyzeIdw(idwPath As String, parts As List(Of SheetMetalPart)) As IdwAnalysisResult
        If String.IsNullOrWhiteSpace(idwPath) OrElse Not File.Exists(idwPath) Then
            Throw New FileNotFoundException("No se encontró el archivo de dibujo .idw seleccionado.", idwPath)
        End If
        If parts Is Nothing Then parts = New List(Of SheetMetalPart)()

        Logger.Write($"=== INICIO Análisis .IDW: {idwPath} ({parts.Count} piezas) ===")

        Dim result As New IdwAnalysisResult With {.IdwPath = idwPath}
        Dim individualSheetByPath As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Dim individualSheetByPn As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Dim otherSheetByPath As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

        Dim prevScreenUpdating As Boolean = True
        Try
            prevScreenUpdating = _inventor.ScreenUpdating
            _inventor.ScreenUpdating = False
        Catch
        End Try

        Dim wasAlreadyOpen As Boolean = False
        Dim oDrw As Inv.DrawingDocument = Nothing

        Try
            oDrw = OpenDrawingDocumentSilent(idwPath, wasAlreadyOpen)
            If oDrw Is Nothing Then
                Throw New InvalidOperationException($"No se pudo abrir el plano: {idwPath}")
            End If

            For Each sheet As Inv.Sheet In oDrw.Sheets
                Dim sheetDisplay As String = GetCleanSheetDisplayName(sheet)
                If String.Equals(GetSheetBaseName(sheet.Name), "CORTE", StringComparison.OrdinalIgnoreCase) Then
                    Continue For
                End If

                result.TotalSheetsAnalyzed += 1

                Dim distinctPartPaths As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
                Dim distinctPartNumbers As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
                Dim hasAssemblyView As Boolean = False

                For Each dv As Inv.DrawingView In sheet.DrawingViews
                    Try
                        Dim desc = dv.ReferencedDocumentDescriptor
                        If desc Is Nothing Then Continue For

                        Dim fullDocPath As String = NormalizePathSafe(desc.FullDocumentName)
                        Dim refDoc As Inv.Document = Nothing
                        Try
                            refDoc = DirectCast(desc.ReferencedDocument, Inv.Document)
                        Catch
                        End Try

                        Dim isAsm As Boolean = False
                        If refDoc IsNot Nothing Then
                            isAsm = (refDoc.DocumentType = Inv.DocumentTypeEnum.kAssemblyDocumentObject)
                        ElseIf fullDocPath.EndsWith(".iam", StringComparison.OrdinalIgnoreCase) Then
                            isAsm = True
                        End If

                        If isAsm Then
                            hasAssemblyView = True
                        ElseIf Not String.IsNullOrEmpty(fullDocPath) Then
                            distinctPartPaths.Add(fullDocPath)
                            Dim pn = SafeGetPartNumber(refDoc)
                            If Not String.IsNullOrWhiteSpace(pn) Then
                                distinctPartNumbers.Add(pn.Trim())
                            End If
                        End If
                    Catch
                    End Try
                Next

                ' Es una hoja individual si no contiene vistas de ensamblaje y referencia un único componente (o su pareja original/espejo)
                Dim isIndividual As Boolean = (Not hasAssemblyView) AndAlso (distinctPartPaths.Count = 1 OrElse (distinctPartPaths.Count = 2 AndAlso distinctPartNumbers.Count <= 1))

                If isIndividual Then
                    result.IndividualSheetsCount += 1
                    For Each pPath In distinctPartPaths
                        If Not individualSheetByPath.ContainsKey(pPath) Then
                            individualSheetByPath(pPath) = sheetDisplay
                        End If
                    Next
                    For Each pn In distinctPartNumbers
                        If Not individualSheetByPn.ContainsKey(pn) Then
                            individualSheetByPn(pn) = sheetDisplay
                        End If
                    Next
                Else
                    For Each pPath In distinctPartPaths
                        If Not otherSheetByPath.ContainsKey(pPath) Then
                            otherSheetByPath(pPath) = sheetDisplay
                        End If
                    Next
                End If
            Next

            For Each part In parts
                Dim foundSheet As String = ""
                Dim otherSheet As String = ""

                Dim mainPath As String = NormalizePathSafe(part.FullPath)
                Dim mirrorPath As String = NormalizePathSafe(If(part.MirrorPartDocument IsNot Nothing, part.MirrorPartDocument.FullFileName, ""))

                If Not String.IsNullOrEmpty(mainPath) AndAlso individualSheetByPath.TryGetValue(mainPath, foundSheet) Then
                    ' Encontrada por ruta exacta
                ElseIf Not String.IsNullOrEmpty(mirrorPath) AndAlso individualSheetByPath.TryGetValue(mirrorPath, foundSheet) Then
                    ' Encontrada por ruta del espejo
                ElseIf Not String.IsNullOrWhiteSpace(part.PartNumber) AndAlso individualSheetByPn.TryGetValue(part.PartNumber.Trim(), foundSheet) Then
                    ' Encontrada por PartNumber exacto en hoja individual
                Else
                    If Not String.IsNullOrEmpty(mainPath) Then otherSheetByPath.TryGetValue(mainPath, otherSheet)
                End If

                Dim item As New IdwPartComparisonItem With {
                    .Part = part,
                    .StockNumber = If(part.StockNumber, ""),
                    .PartNumber = If(part.PartNumber, ""),
                    .Description = If(part.Description, ""),
                    .Material = If(part.Material, ""),
                    .Thickness = part.Thickness,
                    .Quantity = part.Quantity,
                    .IsPresentInIndividualSheet = Not String.IsNullOrWhiteSpace(foundSheet),
                    .FoundSheetName = foundSheet,
                    .FoundInAssemblyOrOtherSheet = otherSheet,
                    .Action = IdwMissingAction.KeepExcluded
                }
                result.Items.Add(item)
            Next

            Logger.Write($"=== FIN Análisis .IDW: {result.IncludedCount} incluidas, {result.MissingCount} faltantes ===")
            Return result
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
    End Function

    Public Function ApplyIdwComparisonActions(idwPath As String, asmDoc As Inv.AssemblyDocument, items As List(Of IdwPartComparisonItem)) As IdwApplyResult
        Dim applyResult As New IdwApplyResult()
        If items Is Nothing OrElse items.Count = 0 Then
            applyResult.SummaryMessage = "No hubo acciones para aplicar."
            Return applyResult
        End If

        Dim toInclude = items.Where(Function(x) Not x.IsPresentInIndividualSheet AndAlso x.Action = IdwMissingAction.IncludeInIdw AndAlso x.Part?.PartDocument IsNot Nothing).ToList()
        Dim toSuppress = items.Where(Function(x) Not x.IsPresentInIndividualSheet AndAlso x.Action = IdwMissingAction.ExcludeFromAssembly AndAlso x.Part IsNot Nothing).ToList()

        ' 1. Desactivar componentes excluidos en el ensamblaje activo
        If toSuppress.Count > 0 Then
            Logger.Write($"[IDW Apply] Desactivando {toSuppress.Count} piezas en ensamblaje...")
            For Each item In toSuppress
                Dim suppressedAny As Boolean = False
                Dim occList As New List(Of Inv.ComponentOccurrence)()
                If item.Part.AllOccurrences IsNot Nothing AndAlso item.Part.AllOccurrences.Count > 0 Then
                    occList.AddRange(item.Part.AllOccurrences)
                ElseIf item.Part.Occurrence IsNot Nothing Then
                    occList.Add(item.Part.Occurrence)
                End If

                For Each occ In occList
                    Try
                        If occ IsNot Nothing AndAlso Not occ.Suppressed Then
                            occ.Suppress()
                            suppressedAny = True
                        End If
                    Catch exOcc As Exception
                        Logger.Write($"  [IDW Apply] Error suprimiendo ocurrencia de {item.Part.FileName}: {exOcc.Message}")
                    End Try
                Next

                If suppressedAny Then
                    applyResult.ComponentsSuppressed += 1
                    applyResult.SuppressedParts.Add(item.Part)
                End If
            Next

            If asmDoc IsNot Nothing Then
                Try
                    asmDoc.Update()
                Catch
                End Try
            End If
        End If

        ' 2. Castear piezas faltantes marcadas en nuevas hojas "Plantilla Legal" (luego del análisis, sin alterar el flujo visual)
        If toInclude.Count > 0 Then
            Logger.Write($"[IDW Apply] Casteando {toInclude.Count} piezas en '{idwPath}'...")
            Dim prevScreenUpdating As Boolean = True
            Try
                prevScreenUpdating = _inventor.ScreenUpdating
                _inventor.ScreenUpdating = False
            Catch
            End Try

            Dim wasAlreadyOpen As Boolean = False
            Dim oDrw As Inv.DrawingDocument = Nothing
            Dim flatGen As New FlatPatternGenerator(_inventor)

            Try
                oDrw = OpenDrawingDocumentSilent(idwPath, wasAlreadyOpen)
                If oDrw Is Nothing Then
                    Throw New InvalidOperationException($"No se pudo abrir el plano para agregar hojas: {idwPath}")
                End If

                Dim legalTemplate = ResolveLegalTemplateSpec(oDrw)
                Dim corteDimStyle As Inv.DimensionStyle = TryGetPreferredDimensionStyle(oDrw.StylesManager)

                For Each item In toInclude
                    Try
                        SyncPartPropertiesForTitleBlock(flatGen, item.Part)
                        Dim newSheet As Inv.Sheet = CreateLegalSheet(oDrw, legalTemplate, item.Part)
                        PopulateLegalPartSheet(oDrw, newSheet, item.Part, flatGen, corteDimStyle)
                        applyResult.SheetsCreated += 1
                    Catch exPart As Exception
                        Logger.Write($"  [IDW Apply] Error casteando hoja para {item.Part.FileName}: {exPart.Message}")
                    End Try
                Next

                If applyResult.SheetsCreated > 0 Then
                    Try
                        oDrw.Update()
                    Catch
                    End Try
                    oDrw.Save()
                End If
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
        End If

        applyResult.SummaryMessage = $"Hojas creadas en .idw (Plantilla Legal): {applyResult.SheetsCreated} | Componentes desactivados en ensamblaje: {applyResult.ComponentsSuppressed}"
        Logger.Write($"=== FIN IDW Apply: {applyResult.SummaryMessage} ===")
        Return applyResult
    End Function

    Private Class LegalTemplateSpec
        Public Property LegalSheetFormat As Inv.SheetFormat
        Public Property ReferenceSheet As Inv.Sheet
        Public Property BorderDef As Inv.BorderDefinition
        Public Property TitleBlockDef As Inv.TitleBlockDefinition
        Public Property TitleBlockLocation As Inv.TitleBlockLocationEnum = Inv.TitleBlockLocationEnum.kBottomRightPosition
        Public Property TitleBlockPrompts As String()
        Public Property SheetSize As Inv.DrawingSheetSizeEnum = Inv.DrawingSheetSizeEnum.kCustomDrawingSheetSize
        Public Property Orientation As Inv.PageOrientationTypeEnum = Inv.PageOrientationTypeEnum.kPortraitPageOrientation
        Public Property WidthCm As Double = 21.59
        Public Property HeightCm As Double = 35.56
    End Class

    Private Function ResolveLegalTemplateSpec(oDrw As Inv.DrawingDocument) As LegalTemplateSpec
        Dim spec As New LegalTemplateSpec()

        ' 1. Buscar SheetFormat "Plantilla Legal" / "Formato Legal" / "Legal"
        Try
            For Each sf As Inv.SheetFormat In oDrw.SheetFormats
                Dim n = If(sf.Name, "").ToUpperInvariant()
                If n.Contains("LEGAL") Then
                    spec.LegalSheetFormat = sf
                    Return spec
                End If
            Next
        Catch
        End Try

        ' 2. Buscar hoja existente en el .idw que tenga borde/cajetín LEGAL o tamaño Legal vertical
        Dim bestRef As Inv.Sheet = Nothing
        For Each s As Inv.Sheet In oDrw.Sheets
            Try
                If String.Equals(GetSheetBaseName(s.Name), "CORTE", StringComparison.OrdinalIgnoreCase) Then Continue For

                Dim borderName = If(s.Border?.Name, "").ToUpperInvariant()
                Dim tbName = If(s.TitleBlock?.Name, "").ToUpperInvariant()
                Dim isPortrait = (s.Height > s.Width)

                Dim isLegalDimensions = (Math.Abs(s.Width - 21.59) < 0.6 AndAlso Math.Abs(s.Height - 35.56) < 0.6)
                If borderName.Contains("LEGAL") OrElse tbName.Contains("LEGAL") OrElse isLegalDimensions Then
                    bestRef = s
                    Exit For
                End If

                If bestRef Is Nothing AndAlso isPortrait AndAlso s.TitleBlock IsNot Nothing Then
                    bestRef = s
                End If
            Catch
            End Try
        Next

        If bestRef Is Nothing AndAlso oDrw.Sheets.Count > 0 Then
            For Each s As Inv.Sheet In oDrw.Sheets
                If Not String.Equals(GetSheetBaseName(s.Name), "CORTE", StringComparison.OrdinalIgnoreCase) Then
                    bestRef = s
                    Exit For
                End If
            Next
        End If

        If bestRef IsNot Nothing Then
            spec.ReferenceSheet = bestRef
            spec.SheetSize = bestRef.Size
            spec.Orientation = bestRef.Orientation
            spec.WidthCm = bestRef.Width
            spec.HeightCm = bestRef.Height
            If bestRef.Border IsNot Nothing Then spec.BorderDef = bestRef.Border.Definition
            If bestRef.TitleBlock IsNot Nothing Then
                spec.TitleBlockDef = bestRef.TitleBlock.Definition
                spec.TitleBlockLocation = bestRef.TitleBlock.Location
                spec.TitleBlockPrompts = ExtractTitleBlockPromptValues(bestRef.TitleBlock)
            End If
            Return spec
        End If

        ' 3. Fallback a definiciones de borde / cajetín Legal dentro del documento
        Try
            For Each bd As Inv.BorderDefinition In oDrw.BorderDefinitions
                If If(bd.Name, "").ToUpperInvariant().Contains("LEGAL") Then
                    spec.BorderDef = bd
                    Exit For
                End If
            Next
            If spec.BorderDef Is Nothing AndAlso oDrw.BorderDefinitions.Count > 0 Then
                spec.BorderDef = oDrw.BorderDefinitions.Item(1)
            End If
        Catch
        End Try

        Try
            For Each td As Inv.TitleBlockDefinition In oDrw.TitleBlockDefinitions
                If If(td.Name, "").ToUpperInvariant().Contains("LEGAL") Then
                    spec.TitleBlockDef = td
                    Exit For
                End If
            Next
            If spec.TitleBlockDef Is Nothing AndAlso oDrw.TitleBlockDefinitions.Count > 0 Then
                spec.TitleBlockDef = oDrw.TitleBlockDefinitions.Item(1)
            End If
        Catch
        End Try

        Return spec
    End Function

    Private Function CreateLegalSheet(oDrw As Inv.DrawingDocument, spec As LegalTemplateSpec, part As SheetMetalPart) As Inv.Sheet
        Dim desiredName As String = BuildUniqueSheetName(oDrw, If(Not String.IsNullOrWhiteSpace(part.StockNumber), part.StockNumber.Trim(), part.PartNumber.Trim()))

        Dim newSheet As Inv.Sheet = Nothing
        If spec.LegalSheetFormat IsNot Nothing Then
            Try
                newSheet = oDrw.Sheets.AddUsingSheetFormat(spec.LegalSheetFormat)
            Catch
                newSheet = oDrw.Sheets.AddUsingSheetFormat(spec.LegalSheetFormat, Nothing, desiredName)
            End Try
            Try
                newSheet.Name = desiredName
            Catch
            End Try
            ' Si la plantilla traía vistas predefinidas, las limpiamos para colocar nuestra vista 3D + desarrollo limpio
            For i As Integer = newSheet.DrawingViews.Count To 1 Step -1
                Try
                    newSheet.DrawingViews.Item(i).Delete()
                Catch
                End Try
            Next
        Else
            If spec.SheetSize = Inv.DrawingSheetSizeEnum.kCustomDrawingSheetSize Then
                newSheet = oDrw.Sheets.Add(Inv.DrawingSheetSizeEnum.kCustomDrawingSheetSize, spec.Orientation, desiredName, spec.WidthCm, spec.HeightCm)
            Else
                newSheet = oDrw.Sheets.Add(spec.SheetSize, spec.Orientation, desiredName)
            End If

            If spec.BorderDef IsNot Nothing Then
                Try
                    newSheet.AddBorder(spec.BorderDef)
                Catch
                End Try
            End If
            If spec.TitleBlockDef IsNot Nothing Then
                Try
                    If spec.TitleBlockPrompts IsNot Nothing AndAlso spec.TitleBlockPrompts.Length > 0 Then
                        newSheet.AddTitleBlock(spec.TitleBlockDef, spec.TitleBlockLocation, spec.TitleBlockPrompts)
                    Else
                        newSheet.AddTitleBlock(spec.TitleBlockDef, spec.TitleBlockLocation)
                    End If
                Catch
                    Try
                        newSheet.AddTitleBlock(spec.TitleBlockDef)
                    Catch
                    End Try
                End Try
            End If
        End If

        Try
            newSheet.Activate()
        Catch
        End Try

        Return newSheet
    End Function

    Private Sub PopulateLegalPartSheet(
        oDrw As Inv.DrawingDocument,
        hoja As Inv.Sheet,
        part As SheetMetalPart,
        flatGen As FlatPatternGenerator,
        dimStyle As Inv.DimensionStyle)

        Dim doc As Inv.PartDocument = part.PartDocument
        Dim tg = _inventor.TransientGeometry

        ' Calcular área útil dentro del marco y por encima del cajetín
        Dim leftX As Double = 1.8
        Dim rightX As Double = hoja.Width - 1.0
        Dim bottomY As Double = 6.2
        Dim topY As Double = hoja.Height - 2.0

        Try
            If hoja.Border IsNot Nothing Then
                Dim rb = hoja.Border.RangeBox
                leftX = rb.MinPoint.X + 0.6
                rightX = rb.MaxPoint.X - 0.6
                bottomY = Math.Max(bottomY, rb.MinPoint.Y + 0.6)
                topY = rb.MaxPoint.Y - 1.6 ' deja margen para cabecera superior "SECTOR INTERVINIENTE"
            End If
        Catch
        End Try

        Try
            If hoja.TitleBlock IsNot Nothing Then
                Dim tbBox = hoja.TitleBlock.RangeBox
                bottomY = Math.Max(bottomY, tbBox.MaxPoint.Y + 0.8)
            End If
        Catch
        End Try

        Dim usableW As Double = Math.Max(8.0, rightX - leftX)
        Dim usableH As Double = Math.Max(12.0, topY - bottomY)
        Dim centerX As Double = (leftX + rightX) / 2.0

        ' Zona superior (~28%): Vista Isométrica 3D plegada y sombreada
        Dim isoZoneH As Double = usableH * 0.27
        Dim isoZoneBottom As Double = topY - isoZoneH
        Dim isoCenterY As Double = isoZoneBottom + isoZoneH / 2.0

        ' Zona inferior (~72%): Desarrollo 2D con notas de pliegue y cotas
        Dim flatZoneTop As Double = isoZoneBottom - 0.6
        Dim flatZoneH As Double = Math.Max(8.0, flatZoneTop - bottomY)
        Dim flatCenterY As Double = bottomY + flatZoneH / 2.0

        ' 1. Insertar vista isométrica 3D plegada
        Try
            Dim optIso As Inv.NameValueMap = _inventor.TransientObjects.CreateNameValueMap()
            optIso.Add("SheetMetalFoldedModel", True)
            Dim isoView = hoja.DrawingViews.AddBaseView(
                DirectCast(doc, Inv._Document),
                tg.CreatePoint2d(centerX, isoCenterY),
                0.2,
                Inv.ViewOrientationTypeEnum.kIsoTopRightViewOrientation,
                Inv.DrawingViewStyleEnum.kShadedDrawingViewStyle,
                Nothing,
                Nothing,
                optIso
            )
            isoView.ShowLabel = False

            If isoView.Width > 0.01 AndAlso isoView.Height > 0.01 Then
                Dim maxIsoW = usableW * 0.65
                Dim maxIsoH = isoZoneH * 0.85
                Dim factor = Math.Min(maxIsoW / isoView.Width, maxIsoH / isoView.Height)
                isoView.Scale = PickStandardScale(isoView.Scale * factor)
                isoView.Position = tg.CreatePoint2d(centerX, isoCenterY)
            End If
        Catch exIso As Exception
            Logger.Write($"  [IDW Legal] Advertencia vista 3D {part.FileName}: {exIso.Message}")
        End Try

        ' 2. Insertar vista de desarrollo (Flat Pattern)
        Dim smDef = TryCast(doc.ComponentDefinition, Inv.SheetMetalComponentDefinition)
        Dim hasFlat As Boolean = (smDef IsNot Nothing AndAlso smDef.HasFlatPattern)

        Dim dims1to1 = flatGen.GetFlatPatternDimensions(doc)
        Dim rawW As Double = If(dims1to1.Item1 > 0.1, dims1to1.Item1, 20.0)
        Dim rawH As Double = If(dims1to1.Item2 > 0.1, dims1to1.Item2, 15.0)

        Dim maxFlatW As Double = Math.Max(4.0, usableW - 2.6)
        Dim maxFlatH As Double = Math.Max(4.0, flatZoneH - 2.6)
        Dim idealScale As Double = Math.Min(maxFlatW / rawW, maxFlatH / rawH)
        Dim chosenScale As Double = PickStandardScale(idealScale)

        Dim optFlat As Inv.NameValueMap = _inventor.TransientObjects.CreateNameValueMap()
        If hasFlat Then
            optFlat.Add("SheetMetalFoldedModel", False)
        End If

        Dim flatView = hoja.DrawingViews.AddBaseView(
            DirectCast(doc, Inv._Document),
            tg.CreatePoint2d(centerX, flatCenterY),
            chosenScale,
            Inv.ViewOrientationTypeEnum.kDefaultViewOrientation,
            Inv.DrawingViewStyleEnum.kHiddenLineRemovedDrawingViewStyle,
            Nothing,
            Nothing,
            optFlat
        )
        flatView.ShowLabel = False

        ' Verificar que no exceda los límites del área asignada tras generar la vista
        If (flatView.Width > maxFlatW OrElse flatView.Height > maxFlatH) AndAlso flatView.Width > 0.01 AndAlso flatView.Height > 0.01 Then
            Dim adjustFactor = Math.Min(maxFlatW / flatView.Width, maxFlatH / flatView.Height)
            flatView.Scale = PickStandardScale(flatView.Scale * adjustFactor)
        End If
        flatView.Position = tg.CreatePoint2d(centerX, flatCenterY)

        Try
            oDrw.Update()
        Catch
        End Try

        ' 3. Agregar notas de plegado (ARRIBA 90° / ABAJO 90°) sobre líneas de pliegue
        AddFlatPatternBendNotes(hoja, flatView)

        ' 4. Agregar cotas generales exteriores (Largo, Ancho) + cotas parciales de pestañas desde pliegues
        AddLegalFlatPatternDimensions(hoja, flatView, dimStyle)
    End Sub

    Private Sub AddFlatPatternBendNotes(hoja As Inv.Sheet, flatView As Inv.DrawingView)
        Try
            Dim bendNotes = hoja.DrawingNotes.BendNotes
            For Each curve As Inv.DrawingCurve In flatView.DrawingCurves
                Try
                    Dim et = curve.EdgeType
                    If et = Inv.DrawingEdgeTypeEnum.kBendUpEdge OrElse et = Inv.DrawingEdgeTypeEnum.kBendDownEdge Then
                        bendNotes.Add(curve)
                    End If
                Catch
                End Try
            Next
        Catch ex As Exception
            Logger.Write($"  [IDW Legal] Advertencia agregando BendNotes: {ex.Message}")
        End Try
    End Sub

    Private Sub AddLegalFlatPatternDimensions(hoja As Inv.Sheet, oView As Inv.DrawingView, dimStyle As Inv.DimensionStyle)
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
            Dim allLineSegments As New List(Of Inv.DrawingCurve)()
            Dim bendLines As New List(Of Inv.DrawingCurve)()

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

                    If isLine Then
                        Dim et = curve.EdgeType
                        If et = Inv.DrawingEdgeTypeEnum.kBendUpEdge OrElse et = Inv.DrawingEdgeTypeEnum.kBendDownEdge Then
                            bendLines.Add(curve)
                        ElseIf et <> Inv.DrawingEdgeTypeEnum.kBendExtentEdge Then
                            allLineSegments.Add(curve)
                        End If
                    End If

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

            ' Si es un círculo completo, acotar diámetro
            If leftCurve IsNot Nothing AndAlso leftCurve Is rightCurve AndAlso leftCurve.CurveType = Inv.CurveTypeEnum.kCircleCurve Then
                Dim intentD = hoja.CreateGeometryIntent(leftCurve)
                Dim dimDia = genDims.AddDiameter(tg.CreatePoint2d(oView.Center.X + oView.Width * 0.45, oView.Center.Y + oView.Height * 0.45), intentD)
                If dimStyle IsNot Nothing Then dimDia.Style = dimStyle
                Return
            End If

            ' Cotas exteriores generales (como 596 abajo y 818 a la derecha en la imagen de ejemplo)
            If leftCurve IsNot Nothing AndAlso rightCurve IsNot Nothing AndAlso leftCurve IsNot rightCurve Then
                Dim i1 = CreateExtremeIntent(hoja, leftCurve, ExtremeSide.Left, minX)
                Dim i2 = CreateExtremeIntent(hoja, rightCurve, ExtremeSide.Right, maxX)
                If i1 IsNot Nothing AndAlso i2 IsNot Nothing Then
                    Dim dimW = genDims.AddLinear(tg.CreatePoint2d(oView.Center.X, minY - 0.8), i1, i2, Inv.DimensionTypeEnum.kHorizontalDimensionType)
                    If dimStyle IsNot Nothing Then dimW.Style = dimStyle
                End If
            End If

            If bottomCurve IsNot Nothing AndAlso topCurve IsNot Nothing AndAlso bottomCurve IsNot topCurve Then
                Dim i1 = CreateExtremeIntent(hoja, bottomCurve, ExtremeSide.Bottom, minY)
                Dim i2 = CreateExtremeIntent(hoja, topCurve, ExtremeSide.Top, maxY)
                If i1 IsNot Nothing AndAlso i2 IsNot Nothing Then
                    Dim dimH = genDims.AddLinear(tg.CreatePoint2d(maxX + 0.8, oView.Center.Y), i1, i2, Inv.DimensionTypeEnum.kVerticalDimensionType)
                    If dimStyle IsNot Nothing Then dimH.Style = dimStyle
                End If
            End If

            ' Cotas parciales de pestañas (distancia perpendicular entre línea de pliegue y borde exterior paralelo más cercano)
            Dim placedFlangeKeys As New HashSet(Of String)()
            For Each bendCurve In bendLines
                Try
                    Dim bsp = bendCurve.StartPoint
                    Dim bep = bendCurve.EndPoint
                    If bsp Is Nothing OrElse bep Is Nothing Then Continue For

                    Dim bdx = bep.X - bsp.X
                    Dim bdy = bep.Y - bsp.Y
                    Dim bLen = Math.Sqrt(bdx * bdx + bdy * bdy)
                    If bLen < 0.05 Then Continue For

                    Dim ux = bdx / bLen
                    Dim uy = bdy / bLen
                    Dim bMidX = (bsp.X + bep.X) / 2.0
                    Dim bMidY = (bsp.Y + bep.Y) / 2.0

                    ' Buscar segmento paralelo cercano cuyo punto medio esté al mismo largo sobre la dirección del pliegue
                    Dim bestOuter As Inv.DrawingCurve = Nothing
                    Dim bestDist As Double = Double.MaxValue
                    Dim bestOMidX As Double = 0.0
                    Dim bestOMidY As Double = 0.0

                    For Each seg In allLineSegments
                        Try
                            Dim osp = seg.StartPoint
                            Dim oep = seg.EndPoint
                            If osp Is Nothing OrElse oep Is Nothing Then Continue For

                            Dim odx = oep.X - osp.X
                            Dim ody = oep.Y - osp.Y
                            Dim oLen = Math.Sqrt(odx * odx + ody * ody)
                            If oLen < 0.05 OrElse oLen > bLen * 1.15 Then Continue For

                            Dim oux = odx / oLen
                            Dim ouy = ody / oLen
                            Dim dot = Math.Abs(ux * oux + uy * ouy)
                            If dot < 0.995 Then Continue For ' Debe ser paralelo (~5°)

                            Dim oMidX = (osp.X + oep.X) / 2.0
                            Dim oMidY = (osp.Y + oep.Y) / 2.0

                            ' Distancia perpendicular entre el pliegue y el segmento paralelo
                            Dim relX = oMidX - bMidX
                            Dim relY = oMidY - bMidY
                            Dim perpDist = Math.Abs(relX * (-uy) + relY * ux)
                            Dim paraOffset = Math.Abs(relX * ux + relY * uy)

                            If perpDist > 0.15 AndAlso perpDist < Math.Min(oView.Width, oView.Height) * 0.4 AndAlso paraOffset <= bLen * 0.45 Then
                                If perpDist < bestDist Then
                                    bestDist = perpDist
                                    bestOuter = seg
                                    bestOMidX = oMidX
                                    bestOMidY = oMidY
                                End If
                            End If
                        Catch
                        End Try
                    Next

                    If bestOuter IsNot Nothing Then
                        Dim key = $"{Math.Round(bestDist, 2)}|{Math.Round(bestOMidX, 1)}|{Math.Round(bestOMidY, 1)}"
                        If Not placedFlangeKeys.Contains(key) Then
                            placedFlangeKeys.Add(key)
                            Dim iBend = hoja.CreateGeometryIntent(bendCurve, Inv.PointIntentEnum.kMidPointIntent)
                            Dim iEdge = hoja.CreateGeometryIntent(bestOuter, Inv.PointIntentEnum.kMidPointIntent)
                            Dim textX = (bMidX + bestOMidX) / 2.0 + (-uy) * 0.15
                            Dim textY = (bMidY + bestOMidY) / 2.0 + ux * 0.15
                            Dim dFlange = genDims.AddLinear(tg.CreatePoint2d(textX, textY), iBend, iEdge, Inv.DimensionTypeEnum.kAlignedDimensionType)
                            If dimStyle IsNot Nothing Then dFlange.Style = dimStyle
                        End If
                    End If
                Catch
                End Try
            Next
        Catch
        End Try
    End Sub

    Private Enum ExtremeSide
        Left
        Right
        Bottom
        Top
    End Enum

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

    Private Sub SyncPartPropertiesForTitleBlock(flatGen As FlatPatternGenerator, part As SheetMetalPart)
        Dim doc = part.PartDocument
        If doc Is Nothing Then Return

        Dim smDef = TryCast(doc.ComponentDefinition, Inv.SheetMetalComponentDefinition)
        If smDef IsNot Nothing AndAlso Not smDef.HasFlatPattern Then
            Try
                flatGen.GetOrCreateFlatPattern(doc)
            Catch
            End Try
        End If

        Dim dimsCm = flatGen.GetFlatPatternDimensions(doc)
        Dim largoMm As Double = Math.Round(dimsCm.Item1 * 10.0, 0)
        Dim anchoMm As Double = Math.Round(dimsCm.Item2 * 10.0, 0)

        Try
            Dim userProps = doc.PropertySets.Item(USER_DEFINED_PROPSET_NAME)
            Dim rawMatPlano As String = If(String.IsNullOrWhiteSpace(part.MaterialPlano), part.Material, part.MaterialPlano)
            Dim matPlano As String = Regex.Replace(If(rawMatPlano, "").Trim(), "^\d+\s*:\s*", "")
            SetOrUpdateUserProp(userProps, "MATERIAL_PLANO", matPlano)
            SetOrUpdateUserProp(userProps, "CANTIDAD_USADA", Math.Max(1, part.Quantity).ToString(CultureInfo.InvariantCulture))
            If largoMm > 0 Then SetOrUpdateUserProp(userProps, "LARGO", $"{largoMm.ToString("0", CultureInfo.InvariantCulture)} mm")
            If anchoMm > 0 Then SetOrUpdateUserProp(userProps, "ANCHO", $"{anchoMm.ToString("0", CultureInfo.InvariantCulture)} mm")
        Catch
        End Try
    End Sub

    Private Shared Sub SetOrUpdateUserProp(userProps As Inv.PropertySet, propName As String, value As String)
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

    Private Shared Function PickStandardScale(rawScale As Double) As Double
        If Double.IsNaN(rawScale) OrElse Double.IsInfinity(rawScale) OrElse rawScale <= 0 Then Return 0.2
        Dim standards As Double() = {1.0, 0.5, 0.4, 0.25, 0.2, 0.125, 0.1, 0.08, 0.05, 0.04, 0.025, 0.02, 0.01}
        For Each s In standards
            If s <= rawScale Then Return s
        Next
        Return 0.01
    End Function

    Private Shared Function TryGetPreferredDimensionStyle(stylesMgr As Inv.DrawingStylesManager) As Inv.DimensionStyle
        For Each nameCandidate In New String() {"COTAS DE CORTE", "Default (ISO)", "Por defecto (ISO)"}
            Try
                Return stylesMgr.DimensionStyles.Item(nameCandidate)
            Catch
            End Try
        Next
        Return Nothing
    End Function

    Private Shared Function ExtractTitleBlockPromptValues(tb As Inv.TitleBlock) As String()
        Dim prompts As New List(Of String)()
        Try
            For Each box As Inv.TextBox In tb.Definition.Sketch.TextBoxes
                If If(box.FormattedText, "").IndexOf("<Prompt", StringComparison.OrdinalIgnoreCase) >= 0 Then
                    Dim val As String = ""
                    Try
                        val = tb.GetResultText(box)
                    Catch
                        val = ""
                    End Try
                    prompts.Add(If(val, ""))
                End If
            Next
        Catch
        End Try
        Return prompts.ToArray()
    End Function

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

    Private Shared Function SafeGetPartNumber(doc As Inv.Document) As String
        If doc Is Nothing Then Return ""
        Try
            Return If(doc.PropertySets.Item("Design Tracking Properties").Item("Part Number").Value?.ToString(), "")
        Catch
            Return ""
        End Try
    End Function

    Private Shared Function NormalizePathSafe(p As String) As String
        If String.IsNullOrWhiteSpace(p) Then Return ""
        Try
            Return Path.GetFullPath(p.Trim())
        Catch
            Return p.Trim()
        End Try
    End Function

    Private Shared Function GetSheetBaseName(rawName As String) As String
        If String.IsNullOrWhiteSpace(rawName) Then Return ""
        Return rawName.Split(":"c)(0).Trim()
    End Function

    Private Shared Function GetCleanSheetDisplayName(sheet As Inv.Sheet) As String
        If sheet Is Nothing Then Return ""
        Return If(sheet.Name, "").Trim()
    End Function

    Private Shared Function BuildUniqueSheetName(oDrw As Inv.DrawingDocument, rawBaseName As String) As String
        Dim cleanBase = Regex.Replace(If(rawBaseName, "PIEZA").Trim(), "[:\\/?*\[\]]", "-")
        If String.IsNullOrWhiteSpace(cleanBase) Then cleanBase = "PIEZA"

        Dim exists As Func(Of String, Boolean) = Function(candidate As String) As Boolean
                                                     For Each s As Inv.Sheet In oDrw.Sheets
                                                         If String.Equals(GetSheetBaseName(s.Name), candidate, StringComparison.OrdinalIgnoreCase) Then
                                                             Return True
                                                         End If
                                                     Next
                                                     Return False
                                                 End Function

        If Not exists(cleanBase) Then Return cleanBase
        Dim idx As Integer = 2
        While exists($"{cleanBase} ({idx})")
            idx += 1
        End While
        Return $"{cleanBase} ({idx})"
    End Function
End Class
