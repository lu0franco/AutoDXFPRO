Imports System
Imports System.Drawing
Imports System.Windows.Forms

Public Enum CorteTargetMode
    NewStandaloneDwg = 0
    AppendToExistingIdw = 1
End Enum

Public Class CorteDestinationDialog
    Inherits Form

    Private rbNewDwg As RadioButton
    Private rbAppendIdw As RadioButton
    Private btnContinue As Button
    Private btnCancel As Button

    Public ReadOnly Property SelectedMode As CorteTargetMode
        Get
            Return If(rbAppendIdw.Checked, CorteTargetMode.AppendToExistingIdw, CorteTargetMode.NewStandaloneDwg)
        End Get
    End Property

    Public Sub New()
        BuildUI()
    End Sub

    Private Sub BuildUI()
        Text = "Generar Hoja CORTE"
        Width = 460
        Height = 230
        FormBorderStyle = FormBorderStyle.FixedDialog
        MaximizeBox = False
        MinimizeBox = False
        StartPosition = FormStartPosition.CenterParent

        Dim lblTitle As New Label With {
            .Text = "¿Cómo deseas generar la tabla de CORTE (escala 1:1)?",
            .Font = New Font(Font.FontFamily, 9.5F, FontStyle.Bold),
            .Location = New Point(18, 16),
            .Size = New Size(410, 24)
        }

        rbNewDwg = New RadioButton With {
            .Text = "Crear un archivo .DWG aparte con la hoja CORTE",
            .Location = New Point(24, 52),
            .Size = New Size(390, 26),
            .Checked = True
        }

        rbAppendIdw = New RadioButton With {
            .Text = "Anexar hoja CORTE a un dibujo .IDW existente",
            .Location = New Point(24, 86),
            .Size = New Size(390, 26)
        }

        Dim lblHint As New Label With {
            .Text = "Si el .idw ya tiene una hoja 'CORTE', podrás elegir reemplazarla.",
            .ForeColor = Color.DimGray,
            .Location = New Point(42, 114),
            .Size = New Size(375, 20)
        }

        btnContinue = New Button With {
            .Text = "Continuar",
            .Location = New Point(236, 148),
            .Size = New Size(95, 30),
            .DialogResult = DialogResult.OK
        }

        btnCancel = New Button With {
            .Text = "Cancelar",
            .Location = New Point(338, 148),
            .Size = New Size(95, 30),
            .DialogResult = DialogResult.Cancel
        }

        Controls.AddRange({lblTitle, rbNewDwg, rbAppendIdw, lblHint, btnContinue, btnCancel})
        AcceptButton = btnContinue
        CancelButton = btnCancel
    End Sub
End Class
