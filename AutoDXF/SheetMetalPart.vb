Imports Inv = Inventor
Imports System.Collections.Generic

Public Class SheetMetalPart
    Public Property FileName As String
    Public Property FullPath As String
    Public Property Occurrence As Inv.ComponentOccurrence
    Public Property AllOccurrences As New List(Of Inv.ComponentOccurrence)()
    Public Property PartDocument As Inv.PartDocument
    Public Property MirrorPartDocument As Inv.PartDocument = Nothing
    Public Property Quantity As Integer
    Public Property Thickness As Double
    Public Property Material As String
    Public Property MaterialPlano As String
    Public Property PartNumber As String
    Public Property Description As String
    Public Property StockNumber As String
    Public Property HasFlatPattern As Boolean
    Public Property FlatPatternLength As Double
    Public Property FlatPatternWidth As Double
    Public Property LargoPlano As Double
    Public Property AnchoPlano As Double
    Public Property CantidadIzquierda As Integer
    Public Property CantidadDerecha As Integer
    Public Property Espejado As Boolean
    Public Property EspejadoDetectadoPor As String = ""  ' "FileName", "MirrorPattern", "PartNumber", "Transform", "iProperty", "Derived"
    Public Property IsSelected As Boolean = True
    Public Property PreviewImagePath As String
    Public Property ThicknessMismatch As Boolean = False
    Public Property ThicknessMismatchMessage As String = ""

    ' === Advertencias de Espejado / LDM ===
    Public Property IsMirroredOccurrence As Boolean = False
    Public Property HasMirrorWarning As Boolean = False
    Public Property MirrorWarningMessage As String = ""

    Public ReadOnly Property HasAnyWarning As Boolean
        Get
            Return ThicknessMismatch OrElse HasMirrorWarning
        End Get
    End Property

    Public ReadOnly Property WarningMessage As String
        Get
            Dim msgs As New List(Of String)()
            If ThicknessMismatch AndAlso Not String.IsNullOrWhiteSpace(ThicknessMismatchMessage) Then
                msgs.Add(ThicknessMismatchMessage.Trim())
            End If
            If HasMirrorWarning AndAlso Not String.IsNullOrWhiteSpace(MirrorWarningMessage) Then
                msgs.Add(MirrorWarningMessage.Trim())
            End If
            Return String.Join(" | ", msgs)
        End Get
    End Property

    Public Sub UpdateWarnings()
        If CantidadDerecha >= 1 AndAlso CantidadIzquierda >= 1 AndAlso Not Espejado Then
            HasMirrorWarning = True
            MirrorWarningMessage = "Posible problema: tiene Cant. Derecha e Izquierda sin Espejado activo."
        Else
            HasMirrorWarning = False
            MirrorWarningMessage = ""
        End If
    End Sub

    ' === Soporte de Estructura Jerárquica y Desplegables ===
    Public Property IsMaster As Boolean = True
    Public Property IsExpanded As Boolean = False
    Public Property ChildParts As New List(Of SheetMetalPart)()

    ' === Interno: PartNumber de la pieza maestra (para agrupar espejos) ===
    Public Property PartNumberOriginal As String = ""

    ' === NUEVO: Soporte para Model States ===
    Public Property ModelStateName As String = ""           ' Nombre del estado de modelo (ej: "primary", "SEPARADOR CARGA")
    Public Property IsModelState As Boolean = False         ' True si es un estado de modelo (no el archivo base)
    Public Property ModelStateDocument As Inv.PartDocument = Nothing  ' Referencia al documento del estado activado

    ' === NUEVO: Identificación única para la grilla ===
    ' Combina FullPath + ModelStateName para identificar de forma única cada fila
    Public ReadOnly Property UniqueId As String
        Get
            Return $"{FullPath}|{ModelStateName}"
        End Get
    End Property
End Class
