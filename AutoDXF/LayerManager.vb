Imports System.Drawing
Imports System.Collections.Generic

Public Class LayerManager
    Public Shared ReadOnly Property DefaultLayers As List(Of LayerConfiguration)
        Get
            Return New List(Of LayerConfiguration) From {
                New LayerConfiguration With {
                    .LayerName = "Geometry",
                    .Type = LayerType.Geometry,
                    .Color = Color.Black,
                    .LineWeight = 0.25
                },
                New LayerConfiguration With {
                    .LayerName = "InteriorGeometry",
                    .Type = LayerType.InteriorGeometry,
                    .Color = Color.Blue,
                    .LineWeight = 0.18
                },
                New LayerConfiguration With {
                    .LayerName = "BendLines",
                    .Type = LayerType.BendLines,
                    .Color = Color.Red,
                    .LineWeight = 0.18
                },
                New LayerConfiguration With {
                    .LayerName = "BendAnnotations",
                    .Type = LayerType.BendAnnotations,
                    .Color = Color.Green,
                    .LineWeight = 0.13
                },
                New LayerConfiguration With {
                    .LayerName = "ToolCenterPoints",
                    .Type = LayerType.ToolCenterPoints,
                    .Color = Color.Magenta,
                    .LineWeight = 0.25
                },
                New LayerConfiguration With {
                    .LayerName = "Threads",
                    .Type = LayerType.Threads,
                    .Color = Color.Cyan,
                    .LineWeight = 0.18
                },
                New LayerConfiguration With {
                    .LayerName = "Text",
                    .Type = LayerType.Text,
                    .Color = Color.Yellow,
                    .LineWeight = 0.25
                },
                New LayerConfiguration With {
                    .LayerName = "Construction",
                    .Type = LayerType.Construction,
                    .Color = Color.Gray,
                    .LineWeight = 0.13
                }
            }
        End Get
    End Property
End Class
