Imports Inv = Inventor
Imports System.IO
Imports System.Collections.Generic

Public Class InventorService
    Private ReadOnly _inventor As Inv.Application
    Private ReadOnly _detector As SheetMetalDetector
    Private ReadOnly _flatPatternGen As FlatPatternGenerator

    ' NUEVO: Instancia del exportador expuesta de forma pública
    Public ReadOnly Property Exporter As DxfExporter

    Public Sub New(inventor As Inv.Application)
        _inventor = inventor
        _detector = New SheetMetalDetector(inventor)
        _flatPatternGen = New FlatPatternGenerator(inventor)

        ' Inicializamos el exportador pasando una configuración por defecto (se puede sobreescribir luego)
        Dim defaultSettings As New ExportSettings()
        _Exporter = New DxfExporter(inventor, defaultSettings)
    End Sub

    Public Function GetActiveAssembly() As Inv.AssemblyDocument
        Try
            Dim doc = _inventor.ActiveDocument
            If doc.DocumentType = Inv.DocumentTypeEnum.kAssemblyDocumentObject Then
                Return DirectCast(doc, Inv.AssemblyDocument)
            End If
            Throw New InvalidOperationException("El documento activo no es un ensamblaje")
        Catch ex As Exception
            Throw New Exception($"Error obteniendo ensamblaje activo: {ex.Message}")
        End Try
    End Function

    Public ReadOnly Property LastScanSummary As String
        Get
            Return _detector.LastScanSummary
        End Get
    End Property

    Public Function FindAllSheetMetalParts() As List(Of SheetMetalPart)
        Logger.Write("InventorService.FindAllSheetMetalParts - Obteniendo ensamblaje activo...")
        Dim asmDoc = GetActiveAssembly()
        Logger.Write($"Ensamblaje activo: {asmDoc.DisplayName}")

        Dim result = _detector.FindSheetMetalParts(asmDoc)
        Logger.Write($"Detector encontró: {result.Count} piezas")

        Return result
    End Function

    Public Sub GenerateFlatPatterns(parts As List(Of SheetMetalPart))
        Logger.Write("=== Iniciar Generar Flat Patterns ===")
        For Each part In parts
            If part.PartDocument IsNot Nothing Then
                Try
                    Dim fp = _flatPatternGen.GetOrCreateFlatPattern(part.PartDocument)
                    part.HasFlatPattern = (fp IsNot Nothing)

                    Dim dims = _flatPatternGen.GetFlatPatternDimensions(part.PartDocument)
                    part.FlatPatternLength = dims.Item1
                    part.FlatPatternWidth = dims.Item2
                    Logger.Write($"    Dimensiones: {part.FlatPatternLength}x{part.FlatPatternWidth}")

                Catch ex As Exception
                    Logger.Write($"    ERROR: {ex.Message}")
                    part.HasFlatPattern = False
                End Try
            End If
        Next
        Logger.Write("=== Fin Generar Flat Patterns ===")
    End Sub

    Public Sub GeneratePreviews(parts As List(Of SheetMetalPart), tempFolder As String)
        If Not Directory.Exists(tempFolder) Then
            Directory.CreateDirectory(tempFolder)
        End If

        For Each part In parts
            Try
                Dim previewPath = System.IO.Path.Combine(tempFolder, $"{Guid.NewGuid()}.png")
                _flatPatternGen.ExportFlatPatternToImage(part.PartDocument, previewPath)
                part.PreviewImagePath = previewPath
            Catch
                part.PreviewImagePath = ""
            End Try
        Next
    End Sub

    Public Function AutoFlipFlatPatterns(parts As List(Of SheetMetalPart)) As String
        Return _flatPatternGen.AlignMirrorParts(parts)
    End Function

    Public Sub GenerateCorteDwg(outputDwgPath As String, parts As List(Of SheetMetalPart), Optional projectCode As String = "OT-00000", Optional assemblyQty As Integer = 1)
        Dim dwgGen As New DwgCorteGenerator(_inventor)
        dwgGen.GenerateCorteDwg(outputDwgPath, parts, projectCode, assemblyQty)
    End Sub

    Public Function HasCorteSheetInIdw(idwPath As String) As Boolean
        Dim dwgGen As New DwgCorteGenerator(_inventor)
        Return dwgGen.HasCorteSheet(idwPath)
    End Function

    Public Sub AppendCorteToIdw(existingIdwPath As String, parts As List(Of SheetMetalPart), Optional projectCode As String = "OT-00000", Optional assemblyQty As Integer = 1, Optional replaceExistingCorte As Boolean = True)
        Dim dwgGen As New DwgCorteGenerator(_inventor)
        dwgGen.AppendCorteToIdw(existingIdwPath, parts, projectCode, assemblyQty, replaceExistingCorte)
    End Sub

    Public Function AnalyzeIdwCoverage(idwPath As String, parts As List(Of SheetMetalPart)) As IdwAnalysisResult
        Dim idwSvc As New IdwDrawingService(_inventor)
        Return idwSvc.AnalyzeIdw(idwPath, parts)
    End Function

    Public Function ApplyIdwComparisonActions(idwPath As String, items As List(Of IdwPartComparisonItem)) As IdwApplyResult
        Dim asmDoc As Inv.AssemblyDocument = Nothing
        Try
            asmDoc = GetActiveAssembly()
        Catch
            asmDoc = Nothing
        End Try
        Dim idwSvc As New IdwDrawingService(_inventor)
        Return idwSvc.ApplyIdwComparisonActions(idwPath, asmDoc, items)
    End Function

    Public Sub BringDrawingToFront(idwPath As String)
        Dim idwSvc As New IdwDrawingService(_inventor)
        idwSvc.BringDrawingToFront(idwPath)
    End Sub
End Class
