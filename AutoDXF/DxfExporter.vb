Imports Inv = Inventor
Imports System
Imports System.IO
Imports File = System.IO.File

Public Class DxfExporter
    Private ReadOnly _inventor As Inv.Application
    Private ReadOnly _settings As ExportSettings

    Public ReadOnly Property Settings As ExportSettings
        Get
            Return _settings
        End Get
    End Property

    Public Sub New(inventor As Inv.Application, settings As ExportSettings)
        _inventor = inventor
        _settings = settings
        Logger.Write("DxfExporter inicializado - Modo Silueta Limpia")
    End Sub

    Public Sub ExportToDxf(part As SheetMetalPart, outputPath As String, Optional mirror As Boolean = False)
        Logger.Write($"=== INICIO ExportToDxf: {part.FileName} (mirror={mirror}) ===")
        Logger.Write($"  OutputPath: {outputPath}")

        ' NUEVO: Usar el PartDocument del estado de modelo (puede ser el FactoryDocument)
        Dim partDoc = part.PartDocument
        If partDoc Is Nothing Then
            Throw New InvalidOperationException($"No se encontró documento para {part.FileName} - Estado: {part.ModelStateName}")
        End If

        Dim sheetMetalDef = TryCast(partDoc.ComponentDefinition, Inv.SheetMetalComponentDefinition)

        If sheetMetalDef Is Nothing Then
            Logger.Write("  ERROR: No es pieza de chapa")
            Throw New InvalidOperationException("No es pieza de chapa")
        End If

        ' Verificar o generar Flat Pattern
        Dim flatPattern = sheetMetalDef.FlatPattern
        If flatPattern Is Nothing Then
            Logger.Write("  No tiene flat pattern generado. Creándolo...")
            Try
                sheetMetalDef.Unfold()
                sheetMetalDef.FlatPattern.ExitEdit()
            Catch ex As Exception
                Logger.Write($"  ERROR creando flat pattern: {ex.Message}")
                Throw New InvalidOperationException("No se pudo generar el desarrollo de la chapa.")
            End Try
        End If

        Dim sOptions As String = "FLAT PATTERN DXF?" &
                                 "AcadVersion=2000" &
                                 "&InvisibleLayers=IV_BEND;IV_BEND_DOWN;IV_BEND_ANOTATION;IV_TANGENT;IV_ROLL_ANOTATION;IV_TEXT;IV_TOOL_CENTER_POINTS;IV_ARC_CENTERS"

        If _settings.SplineToArc Then
            sOptions &= "&SimplifySplines=True&SplineTolerance=0.01"
        End If

        Logger.Write($"  Intentando exportación directa con InvisibleLayers: {sOptions}")

        Try
            sheetMetalDef.DataIO.WriteDataToFile(sOptions, outputPath)
        Catch ex As Exception
            Logger.Write($"  La sintaxis web falló ({ex.Message}). Intentando formato alternativo de cadena...")
            Dim sOptionsAlternative As String = "FLAT PATTERN DXF?InvisibleLayers=IV_BEND;IV_BEND_DOWN;IV_BEND_ANOTATION;IV_TANGENT;IV_TEXT;IV_ARC_CENTERS"
            sheetMetalDef.DataIO.WriteDataToFile(sOptionsAlternative, outputPath)
        End Try

        ' Aplicar espejo horizontal al DXF si es cara opuesta (IZQUIERDA)
        If mirror Then
            Logger.Write("  Aplicando espejo horizontal al DXF via DxfMirror...")
            DxfMirror.MirrorHorizontal(outputPath)
        End If

        ' Validación final en disco
        If File.Exists(outputPath) Then
            Dim fileSize = New FileInfo(outputPath).Length
            Logger.Write($"  Archivo creado con éxito: {outputPath} ({fileSize} bytes)")
        Else
            Logger.Write("  ERROR: El archivo no se creó en el disco.")
            Throw New FileNotFoundException("El archivo DXF no se generó.")
        End If

        Logger.Write($"=== FIN ExportToDxf: {part.FileName} ===")

        ' PLAN DE CONTINGENCIA FINAL
        sheetMetalDef.DataIO.WriteDataToFile("FLAT PATTERN DXF", outputPath)
        Logger.Write("  Exportación básica de emergencia realizada.")

        If mirror Then
            Logger.Write("  [Post-Process] Aplicando espejo horizontal...")
            DxfMirror.MirrorHorizontal(outputPath)
        End If

        ' 2. INYECCIÓN DE PROPIEDADES
        If _settings.EmbedPropertiesInDxf Then
            Logger.Write("  [Post-Process] Ejecutando inyector de metadatos nativos...")
            DxfDocumentPropertiesInjector.InjectProperties(outputPath, part, mirror)
        End If

        Dim capasABorrar As String() = {"IV_ARC_CENTERS", "IV_BENDS", "IV_TANGENT", "IV_BEND", "IV_BEND_DOWN"}
        DxfLayerCleaner.DeepCleanLayers(outputPath, capasABorrar)

        Logger.Write($"=== FIN ExportToDxf EXCELENTE: {part.FileName} ===")
    End Sub

    Public Function GenerateFileName(part As SheetMetalPart, Optional suffix As String = "") As String
        Dim template = _settings.FileNamingTemplate
        Dim result = template.
            Replace("{PartNumber}", If(part.PartNumber, "NO_PN")).
            Replace("{Thickness}", part.Thickness.ToString("F1")).
            Replace("{Material}", If(part.Material, "NO_MAT")).
            Replace("{Description}", If(part.Description, "NO_DESC")).
            Replace("{FileName}", System.IO.Path.GetFileNameWithoutExtension(part.FileName)).
            Replace("{ModelState}", If(part.ModelStateName, "primary"))

        ' NUEVO: Si es un estado de modelo que no es primary, agregarlo al nombre
        Dim stateSuffix As String = ""
        If part.IsModelState AndAlso part.ModelStateName <> "primary" Then
            stateSuffix = $"_{part.ModelStateName}"
        End If

        For Each c In System.IO.Path.GetInvalidFileNameChars()
            result = result.Replace(c, "_"c)
        Next

        Return result & stateSuffix & suffix & ".dxf"
    End Function

    Public Function GetOutputFolder(part As SheetMetalPart) As String
        Dim baseFolder = _settings.OutputFolder

        If _settings.CreateSubfoldersByThickness Then
            baseFolder = System.IO.Path.Combine(baseFolder, $"t={part.Thickness:F1}mm")
        End If

        If _settings.CreateSubfoldersByMaterial Then
            baseFolder = System.IO.Path.Combine(baseFolder, part.Material)
        End If

        If Not Directory.Exists(baseFolder) Then
            Directory.CreateDirectory(baseFolder)
        End If

        Return baseFolder
    End Function
End Class
