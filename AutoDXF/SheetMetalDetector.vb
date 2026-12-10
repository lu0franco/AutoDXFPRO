Imports Inventor
Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions

Public Class SheetMetalDetector
    Private ReadOnly _inventor As Inventor.Application

    Public Property LastScanSummary As String = ""

    Private _scannedCount As Integer
    Private _suppressedCount As Integer
    Private _virtualCount As Integer
    Private _nonSheetMetalCount As Integer
    Private _errorCount As Integer

    Private Class CachedPartProps
        Public Property PartNumber As String
        Public Property Description As String
        Public Property StockNumber As String
        Public Property MaterialPlano As String
        Public Property Material As String
        Public Property Thickness As Double
        Public Property IsDerivedMirror As Boolean
        Public Property DerivedNormalPN As String
    End Class

    Private _propsCache As Dictionary(Of String, CachedPartProps)

    Public Sub New(inventor As Inventor.Application)
        _inventor = inventor
    End Sub

    Public Function FindSheetMetalParts(asmDoc As AssemblyDocument) As List(Of SheetMetalPart)
        Logger.Write("=== INICIO BUSQUEDA DE PIEZAS DE CHAPA ===")
        Dim flatParts As New List(Of SheetMetalPart)()
        _propsCache = New Dictionary(Of String, CachedPartProps)(StringComparer.OrdinalIgnoreCase)

        _scannedCount = 0
        _suppressedCount = 0
        _virtualCount = 0
        _nonSheetMetalCount = 0
        _errorCount = 0

        Dim topOccurrences = asmDoc.ComponentDefinition.Occurrences
        Logger.Write($"  Ocurrencias raíz en '{asmDoc.DisplayName}': {topOccurrences.Count}")

        For Each occ As ComponentOccurrence In topOccurrences
            Try
                FindSheetMetalPartsRecursive(occ, flatParts)
            Catch ex As Exception
                _errorCount += 1
                Logger.Write($"  [Detector] Error en ocurrencia raíz {occ.Name}: {ex.Message}")
            End Try
        Next

        Logger.Write($"  Piezas encontradas antes de consolidar LDM: {flatParts.Count}")
        Dim masterParts = ConsolidateLdmParts(flatParts)
        masterParts.Sort(Function(a, b)
                             Dim codeA As String = If(Not String.IsNullOrWhiteSpace(a.StockNumber), a.StockNumber.Trim(), If(a.PartNumber, "").Trim())
                             Dim codeB As String = If(Not String.IsNullOrWhiteSpace(b.StockNumber), b.StockNumber.Trim(), If(b.PartNumber, "").Trim())
                             Dim cmp As Integer = CompareNaturalStrings(codeA, codeB)
                             If cmp <> 0 Then Return cmp
                             Return CompareNaturalStrings(If(a.PartNumber, "").Trim(), If(b.PartNumber, "").Trim())
                         End Function)
        Logger.Write($"  Piezas después de consolidar LDM: {masterParts.Count}")

        LastScanSummary = $"Ocurrencias: {_scannedCount} | Chapa (instancias): {flatParts.Count} | Filas LDM: {masterParts.Count} | Otras piezas: {_nonSheetMetalCount} | Suprimidas: {_suppressedCount} | Virtuales: {_virtualCount} | Errores: {_errorCount}"
        Logger.Write($"=== FIN BUSQUEDA ({LastScanSummary}) -> {masterParts.Count} maestras ===")
        Return masterParts
    End Function

    Private Sub FindSheetMetalPartsRecursive(occ As ComponentOccurrence, flatParts As List(Of SheetMetalPart))
        _scannedCount += 1

        ' 1. EVITAR CRASH CON COMPONENTES SUPRIMIDOS
        Try
            If occ.Suppressed Then
                _suppressedCount += 1
                Exit Sub
            End If
        Catch
        End Try

        ' 2. VERIFICAR TIPO DE DEFINICIÓN DE FORMA RÁPIDA (sin abrir Document/PropertySets en tornillos/piezas comunes)
        Dim compDef As ComponentDefinition = Nothing
        Dim defType As ObjectTypeEnum = ObjectTypeEnum.kGenericObject
        Dim hasDefType As Boolean = False

        Try
            compDef = occ.Definition
            If compDef IsNot Nothing Then
                defType = compDef.Type
                hasDefType = True
            End If
        Catch
            compDef = Nothing
        End Try

        If hasDefType Then
            If defType = ObjectTypeEnum.kVirtualComponentDefinitionObject Then
                _virtualCount += 1
                Exit Sub
            End If

            ' Pieza estándar NO chapa -> salir inmediatamente sin consultar Document ni loguear a disco
            If defType = ObjectTypeEnum.kPartComponentDefinitionObject Then
                _nonSheetMetalCount += 1
                Exit Sub
            End If

            ' Subensamblaje o conjunto soldado -> recursividad
            If defType = ObjectTypeEnum.kAssemblyComponentDefinitionObject OrElse
               defType = ObjectTypeEnum.kWeldmentComponentDefinitionObject Then
                RecurseSubOccurrences(occ, compDef, flatParts)
                Exit Sub
            End If
        Else
            ' Fallback si compDef falló (ej. Express Mode / no cargado)
            Try
                If occ.DefinitionDocumentType = DocumentTypeEnum.kAssemblyDocumentObject Then
                    RecurseSubOccurrences(occ, Nothing, flatParts)
                    Exit Sub
                End If
            Catch
            End Try
        End If

        ' 3. OBTENER PartDocument SOLO PARA PIEZAS DE CHAPA (o caso indeterminado)
        Dim partDoc As PartDocument = Nothing
        Try
            If compDef IsNot Nothing Then
                partDoc = TryCast(compDef.Document, PartDocument)
            End If
        Catch
        End Try

        If partDoc Is Nothing Then
            Try
                Dim desc = occ.ReferencedDocumentDescriptor
                If desc IsNot Nothing AndAlso desc.ReferencedDocument IsNot Nothing Then
                    partDoc = TryCast(desc.ReferencedDocument, PartDocument)
                End If
            Catch
            End Try
        End If

        If partDoc Is Nothing Then
            _errorCount += 1
            Exit Sub
        End If

        ' 4. CONFIRMAR CHAPA (si no vino ya confirmado como kSheetMetalComponentDefinitionObject)
        Dim isSheetMetal As Boolean = (hasDefType AndAlso defType = ObjectTypeEnum.kSheetMetalComponentDefinitionObject)
        If Not isSheetMetal Then
            Try
                If partDoc.ComponentDefinition IsNot Nothing AndAlso
                   (partDoc.ComponentDefinition.Type = ObjectTypeEnum.kSheetMetalComponentDefinitionObject OrElse
                    TypeOf partDoc.ComponentDefinition Is SheetMetalComponentDefinition) Then
                    isSheetMetal = True
                ElseIf String.Equals(If(partDoc.SubType, ""), "{9C464203-9BAE-11D3-8BAD-0060B0CE6DCB}", StringComparison.OrdinalIgnoreCase) Then
                    isSheetMetal = True
                End If
            Catch
            End Try
        End If

        If Not isSheetMetal Then
            _nonSheetMetalCount += 1
            Exit Sub
        End If

        ' 5. EXTRAER DATOS Y MODEL STATE
        Try
            Dim activeModelStateName As String = "primary"
            Try
                activeModelStateName = occ.ActiveModelState
                If String.IsNullOrEmpty(activeModelStateName) Then
                    activeModelStateName = "primary"
                End If
            Catch
                activeModelStateName = "primary"
            End Try

            Dim newPart As New SheetMetalPart()
            newPart.Occurrence = occ
            newPart.AllOccurrences.Add(occ)
            newPart.FullPath = If(Not String.IsNullOrEmpty(partDoc.FullFileName), partDoc.FullFileName, partDoc.DisplayName)
            newPart.FileName = If(Not String.IsNullOrEmpty(partDoc.FullFileName), System.IO.Path.GetFileName(partDoc.FullFileName), partDoc.DisplayName)
            newPart.ModelStateName = activeModelStateName
            newPart.IsModelState = Not IsPrimaryModelState(activeModelStateName)
            newPart.Quantity = 1
            newPart.PartDocument = partDoc

            ExtractProperties(newPart)

            flatParts.Add(newPart)
        Catch exProc As Exception
            _errorCount += 1
            Logger.Write($"  [Detector] Error procesando chapa: {exProc.Message}")
        End Try
    End Sub

    Private Sub RecurseSubOccurrences(occ As ComponentOccurrence, compDef As ComponentDefinition, flatParts As List(Of SheetMetalPart))
        Dim subOccs As ComponentOccurrences = Nothing
        Try
            subOccs = occ.SubOccurrences
        Catch
        End Try

        If (subOccs Is Nothing OrElse subOccs.Count = 0) AndAlso compDef IsNot Nothing AndAlso TypeOf compDef Is AssemblyComponentDefinition Then
            Try
                subOccs = DirectCast(compDef, AssemblyComponentDefinition).Occurrences
            Catch
            End Try
        End If

        If subOccs IsNot Nothing AndAlso subOccs.Count > 0 Then
            For Each subOcc As ComponentOccurrence In subOccs
                Try
                    FindSheetMetalPartsRecursive(subOcc, flatParts)
                Catch exRecurse As Exception
                    _errorCount += 1
                    Logger.Write($"  [Detector] Error en subocurrencia: {exRecurse.Message}")
                End Try
            Next
        End If
    End Sub

    Private Sub ExtractProperties(part As SheetMetalPart)
        Dim doc = part.PartDocument
        If doc Is Nothing Then Exit Sub

        Try
            Dim cacheKey As String = $"{part.FullPath}|{part.ModelStateName}"
            Dim cached As CachedPartProps = Nothing

            If _propsCache Is Nothing OrElse Not _propsCache.TryGetValue(cacheKey, cached) Then
                cached = New CachedPartProps()
                Dim designTracking = doc.PropertySets.Item("Design Tracking Properties")

                Try
                    cached.PartNumber = If(designTracking.Item("Part Number").Value?.ToString(), "")
                Catch
                    cached.PartNumber = ""
                End Try
                If String.IsNullOrWhiteSpace(cached.PartNumber) Then
                    cached.PartNumber = System.IO.Path.GetFileNameWithoutExtension(part.FileName)
                End If

                Try
                    cached.Description = If(designTracking.Item("Description").Value?.ToString(), "")
                Catch
                    cached.Description = ""
                End Try

                Try
                    cached.StockNumber = If(designTracking.Item("Stock Number").Value?.ToString(), "")
                Catch
                    cached.StockNumber = ""
                End Try

                Try
                    Dim userProps = doc.PropertySets.Item("Inventor User Defined Properties")
                    cached.MaterialPlano = If(userProps.Item("MATERIAL_PLANO").Value?.ToString(), "")
                Catch
                    cached.MaterialPlano = ""
                End Try

                Try
                    Dim rawMat As String = If(doc.ActiveMaterial?.Name, "Generic")
                    cached.Material = Regex.Replace(rawMat.Trim(), "^\d+\s*:\s*", "").Trim()
                    If String.IsNullOrWhiteSpace(cached.Material) Then cached.Material = "Generic"
                Catch
                    cached.Material = "Generic"
                End Try

                Dim smDef = TryCast(doc.ComponentDefinition, SheetMetalComponentDefinition)
                If smDef IsNot Nothing Then
                    Try
                        cached.Thickness = smDef.Thickness.Value * 10.0
                    Catch
                        cached.Thickness = 0.0
                    End Try
                End If

                cached.IsDerivedMirror = IsDerivedMirror(doc)
                If cached.IsDerivedMirror Then
                    cached.DerivedNormalPN = GetNormalPNFromMirror(doc, cached.PartNumber)
                Else
                    cached.DerivedNormalPN = ""
                End If

                If _propsCache IsNot Nothing Then
                    _propsCache(cacheKey) = cached
                End If
            End If

            part.PartNumber = cached.PartNumber
            part.Description = cached.Description
            part.StockNumber = cached.StockNumber
            part.MaterialPlano = cached.MaterialPlano
            part.Material = cached.Material
            part.Thickness = cached.Thickness

            part.IsMirroredOccurrence = False
            part.Espejado = False
            part.EspejadoDetectadoPor = ""

            If part.Occurrence IsNot Nothing AndAlso IsMirrorPattern(part.Occurrence) Then
                part.IsMirroredOccurrence = True
                part.EspejadoDetectadoPor = "MirrorPattern"
            End If

            If Not part.IsMirroredOccurrence AndAlso part.Occurrence IsNot Nothing AndAlso IsMirroredTransform(part.Occurrence) Then
                part.IsMirroredOccurrence = True
                part.EspejadoDetectadoPor = "Transform"
            End If

            If Not part.IsMirroredOccurrence AndAlso cached.IsDerivedMirror Then
                part.IsMirroredOccurrence = True
                part.EspejadoDetectadoPor = "DerivedMirror"
            End If

            If Not part.IsMirroredOccurrence AndAlso Not String.IsNullOrWhiteSpace(part.Description) Then
                Dim descUpper = part.Description.ToUpperInvariant()
                If descUpper.Contains("SIMETRIA") OrElse descUpper.Contains("SIMETRÍA") OrElse
                   descUpper.Contains("ESPEJO") OrElse descUpper.Contains("MIRROR") OrElse
                   Regex.IsMatch(descUpper, "\b(IZQ|IZQUIERDA)\b") Then
                    part.IsMirroredOccurrence = True
                    part.EspejadoDetectadoPor = "Description"
                End If
            End If

            If Not part.IsMirroredOccurrence AndAlso Not String.IsNullOrWhiteSpace(part.FileName) Then
                Dim nameNoExt = System.IO.Path.GetFileNameWithoutExtension(part.FileName).ToUpperInvariant()
                If HasMirrorMarker(nameNoExt) Then
                    part.IsMirroredOccurrence = True
                    part.EspejadoDetectadoPor = "FileName"
                End If
            End If

            If Not part.IsMirroredOccurrence AndAlso Not String.IsNullOrWhiteSpace(part.PartNumber) Then
                Dim pnUpper = part.PartNumber.ToUpperInvariant()
                If HasMirrorMarker(pnUpper) Then
                    part.IsMirroredOccurrence = True
                    part.EspejadoDetectadoPor = "PartNumber"
                End If
            End If

            If part.IsMirroredOccurrence Then
                part.PartNumberOriginal = If(Not String.IsNullOrWhiteSpace(cached.DerivedNormalPN), cached.DerivedNormalPN, StripMIR(part.PartNumber))
                part.CantidadIzquierda = 1
                part.CantidadDerecha = 0
            Else
                part.PartNumberOriginal = part.PartNumber
                part.CantidadIzquierda = 0
                part.CantidadDerecha = 1
            End If

        Catch ex As Exception
            Logger.Write($"  [Detector] Error extrayendo propiedades de {doc.DisplayName}: {ex.Message}")
        End Try
    End Sub

    Private Function IsMirrorPattern(occ As ComponentOccurrence) As Boolean
        Try
            Dim parentPattern As OccurrencePattern = occ.PatternOccurrence?.ParentPattern
            If parentPattern IsNot Nothing Then
                Dim typeName As String = Microsoft.VisualBasic.Information.TypeName(parentPattern)
                If typeName.Contains("Mirror") OrElse parentPattern.Type.ToString().Contains("Mirror") Then
                    Return True
                End If
            End If
        Catch
        End Try
        Return False
    End Function

    Private Function IsMirroredTransform(occ As ComponentOccurrence) As Boolean
        Try
            Dim m As Matrix = occ.Transformation
            If m Is Nothing Then Return False
            Dim a11 = m.Cell(1, 1), a12 = m.Cell(1, 2), a13 = m.Cell(1, 3)
            Dim a21 = m.Cell(2, 1), a22 = m.Cell(2, 2), a23 = m.Cell(2, 3)
            Dim a31 = m.Cell(3, 1), a32 = m.Cell(3, 2), a33 = m.Cell(3, 3)
            Dim det = a11 * (a22 * a33 - a23 * a32) -
                      a12 * (a21 * a33 - a23 * a31) +
                      a13 * (a21 * a32 - a22 * a31)
            Return det < -0.5
        Catch
            Return False
        End Try
    End Function

    Private Function IsDerivedMirror(partDoc As PartDocument) As Boolean
        Try
            Dim refComponents = partDoc.ComponentDefinition.ReferenceComponents
            If refComponents IsNot Nothing AndAlso refComponents.DerivedPartComponents.Count > 0 Then
                For Each derived As DerivedPartComponent In refComponents.DerivedPartComponents
                    Try
                        Dim defObj As Object = derived.Definition
                        If defObj IsNot Nothing AndAlso CBool(defObj.Mirror) Then
                            Return True
                        End If
                    Catch
                    End Try
                Next
            End If
        Catch
        End Try
        Return False
    End Function

    Private Shared Function HasMirrorMarker(upperText As String) As Boolean
        If String.IsNullOrWhiteSpace(upperText) Then Return False
        Return upperText.Contains("_MIR") OrElse upperText.Contains("-MIR") OrElse upperText.Contains(" MIR") OrElse
               upperText.Contains("(MIR") OrElse upperText.EndsWith("MIR") OrElse
               upperText.Contains("SIMETRIA") OrElse upperText.Contains("SIMETRÍA") OrElse
               upperText.Contains("_SIM") OrElse upperText.Contains("-SIM") OrElse
               upperText.Contains("_IZQ") OrElse upperText.Contains("-IZQ") OrElse upperText.EndsWith(" IZQ")
    End Function

    Private Function GetNormalPNFromMirror(partDoc As PartDocument, pnActual As String) As String
        Try
            Dim refComponents = partDoc.ComponentDefinition.ReferenceComponents
            If refComponents.DerivedPartComponents.Count > 0 Then
                Dim derived = refComponents.DerivedPartComponents.Item(1)
                Dim referedDoc = derived.ReferencedDocumentDescriptor.ReferencedDocument
                Dim pnRef = GetSafePN(referedDoc)
                If pnRef <> "" Then
                    Return pnRef
                End If
            End If
        Catch
        End Try

        If pnActual <> "" Then
            Return StripMIR(pnActual)
        End If

        Return ""
    End Function

    Private Function GetSafePN(d As Document) As String
        Try
            Return d.PropertySets.Item("Design Tracking Properties").Item("Part Number").Value.ToString()
        Catch
            Return ""
        End Try
    End Function

    Private Shared Function StripMIR(s As String) As String
        If String.IsNullOrWhiteSpace(s) Then Return ""
        Dim t As String = s.Trim()
        t = Regex.Replace(t, "(_MIR|-MIR|\s+MIR|\(MIR\)|MIR|_SIM|-SIM|\s+SIMETRIA|\s+SIMETRÍA|_IZQ|-IZQ|\s+IZQ|_DER|-DER|\s+DER)$", "", RegexOptions.IgnoreCase)
        Return t.Trim()
    End Function

    Private Shared Function IsPrimaryModelState(stateName As String) As Boolean
        If String.IsNullOrWhiteSpace(stateName) Then Return True
        Dim s = stateName.Trim()
        Return String.Equals(s, "primary", StringComparison.OrdinalIgnoreCase) OrElse
               String.Equals(s, "[primary]", StringComparison.OrdinalIgnoreCase) OrElse
               String.Equals(s, "principal", StringComparison.OrdinalIgnoreCase) OrElse
               String.Equals(s, "[principal]", StringComparison.OrdinalIgnoreCase)
    End Function

    Private Shared Function BuildLdmGroupKey(p As SheetMetalPart) As String
        Dim basePnSource = If(Not String.IsNullOrWhiteSpace(p.PartNumberOriginal), p.PartNumberOriginal, p.PartNumber)
        Dim pnKey = StripMIR(basePnSource).ToUpperInvariant()
        Dim stockKey = StripMIR(p.StockNumber).ToUpperInvariant()
        Dim rawMat = Regex.Replace(If(p.Material, "").Trim(), "^\d+\s*:\s*", "").Trim()
        Dim matKey = rawMat.ToUpperInvariant()
        Dim thkKey = Math.Round(p.Thickness, 2).ToString("F2", CultureInfo.InvariantCulture)

        If String.IsNullOrEmpty(pnKey) AndAlso String.IsNullOrEmpty(stockKey) Then
            Return $"{If(p.FullPath, "").ToUpperInvariant()}|{matKey}|{thkKey}"
        End If

        Return $"{pnKey}|{stockKey}|{matKey}|{thkKey}"
    End Function

    Private Sub TryReadCustomSidesFromProperties(doc As PartDocument, ByRef customDer As Integer, ByRef customIzq As Integer)
        customDer = 0
        customIzq = 0
        If doc Is Nothing Then Exit Sub
        Try
            Dim userProps = doc.PropertySets.Item("Inventor User Defined Properties")
            Try
                Dim vDer = userProps.Item("CANTIDAD_DERECHA").Value
                If vDer IsNot Nothing Then Integer.TryParse(vDer.ToString().Trim(), customDer)
            Catch
            End Try
            Try
                Dim vIzq = userProps.Item("CANTIDAD_IZQUIERDA").Value
                If vIzq IsNot Nothing Then Integer.TryParse(vIzq.ToString().Trim(), customIzq)
            Catch
            End Try
        Catch
        End Try
    End Sub

    Private Function ConsolidateLdmParts(parts As List(Of SheetMetalPart)) As List(Of SheetMetalPart)
        Dim grouped As New Dictionary(Of String, SheetMetalPart)(StringComparer.OrdinalIgnoreCase)
        Dim orderedResult As New List(Of SheetMetalPart)()

        For Each p In parts
            Dim key As String = BuildLdmGroupKey(p)

            If Not grouped.ContainsKey(key) Then
                p.IsMaster = True
                p.ChildParts.Clear()
                p.Quantity = p.CantidadDerecha + p.CantidadIzquierda
                grouped.Add(key, p)
                orderedResult.Add(p)
            Else
                Dim existing = grouped(key)
                existing.CantidadDerecha += p.CantidadDerecha
                existing.CantidadIzquierda += p.CantidadIzquierda
                existing.Quantity = existing.CantidadDerecha + existing.CantidadIzquierda
                If p.AllOccurrences IsNot Nothing AndAlso p.AllOccurrences.Count > 0 Then
                    existing.AllOccurrences.AddRange(p.AllOccurrences)
                End If

                If p.IsMirroredOccurrence AndAlso existing.MirrorPartDocument Is Nothing AndAlso p.PartDocument IsNot Nothing AndAlso p.PartDocument IsNot existing.PartDocument Then
                    existing.MirrorPartDocument = p.PartDocument
                End If

                ' Si el primer elemento era espejado/SIMETRIA y ahora llega el normal (DER), preservamos el documento espejo y usamos el normal como base
                If existing.IsMirroredOccurrence AndAlso Not p.IsMirroredOccurrence Then
                    If existing.MirrorPartDocument Is Nothing AndAlso existing.PartDocument IsNot Nothing AndAlso existing.PartDocument IsNot p.PartDocument Then
                        existing.MirrorPartDocument = existing.PartDocument
                    End If
                    existing.Occurrence = p.Occurrence
                    existing.PartDocument = p.PartDocument
                    existing.FullPath = p.FullPath
                    existing.FileName = p.FileName
                    existing.PartNumber = p.PartNumber
                    existing.StockNumber = p.StockNumber
                    existing.Description = p.Description
                    existing.ModelStateName = p.ModelStateName
                    existing.IsModelState = p.IsModelState
                    existing.ModelStateDocument = p.ModelStateDocument
                    existing.IsMirroredOccurrence = False
                End If
            End If
        Next

        For Each part In orderedResult
            ' Si el archivo tiene propiedades explícitas CANTIDAD_DERECHA y CANTIDAD_IZQUIERDA >= 1 y la detección solo vio un lado, las respetamos
            Dim propDer As Integer = 0
            Dim propIzq As Integer = 0
            TryReadCustomSidesFromProperties(part.PartDocument, propDer, propIzq)
            If propDer >= 1 AndAlso propIzq >= 1 AndAlso (part.CantidadDerecha = 0 OrElse part.CantidadIzquierda = 0) Then
                part.CantidadDerecha = propDer
                part.CantidadIzquierda = propIzq
                part.Quantity = propDer + propIzq
            End If

            ' Regla principal: si tiene Derecha (>=1) e Izquierda (>=1), tildar Espejado automáticamente
            If part.CantidadDerecha >= 1 AndAlso part.CantidadIzquierda >= 1 Then
                part.Espejado = True
            Else
                part.Espejado = False
            End If

            part.UpdateWarnings()
        Next

        Return orderedResult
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
End Class
