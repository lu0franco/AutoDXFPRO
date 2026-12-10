Imports System.Drawing

Public Class LayerConfiguration
    Public Property LayerName As String
    Public Property Type As LayerType
    Public Property Color As Color
    Public Property IsVisible As Boolean = True
    Public Property LineType As String = "Continuous"
    Public Property LineWeight As Double = 0.25
End Class

Public Enum LayerType
    Geometry
    InteriorGeometry
    BendLines
    BendAnnotations
    ToolCenterPoints
    Threads
    Text
    Construction
End Enum
