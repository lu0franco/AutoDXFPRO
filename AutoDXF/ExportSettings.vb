Public Class ExportSettings
    Public Property IncludeBendLines As Boolean = True
    Public Property IncludeBendAnnotations As Boolean = True
    Public Property SplineToArc As Boolean = True
    Public Property Tolerance As Double = 0.01
    Public Property DxfVersion As String = "R12"
    Public Property LayerMapping As String = "Default"
    Public Property EmbedPropertiesInDxf As Boolean = True
    Public Property OutputFolder As String
    Public Property CreateSubfoldersByThickness As Boolean = True
    Public Property CreateSubfoldersByMaterial As Boolean = False
    ' NUEVO: Agregado placeholder {ModelState} para estados de modelo
    Public Property FileNamingTemplate As String = "{PartNumber}_{Thickness}mm_{ModelState}"
End Class
