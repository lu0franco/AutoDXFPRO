Imports System
Imports System.Collections.Generic
Imports System.ComponentModel
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms

Public Class IdwComparisonDialog
    Inherits Form

    Private ReadOnly _analysis As IdwAnalysisResult
    Private ReadOnly _bindingList As New BindingList(Of IdwPartComparisonItem)()

    Private dgCompare As DataGridView
    Private chkShowIncluded As CheckBox
    Private btnIncludeAllMissing As Button
    Private btnKeepAllExcluded As Button
    Private btnApply As Button
    Private btnCancel As Button
    Private lblSummary As Label

    Public ReadOnly Property Items As List(Of IdwPartComparisonItem)
        Get
            Return _analysis.Items
        End Get
    End Property

    Public Sub New(analysis As IdwAnalysisResult)
        _analysis = analysis
        BuildUI()
        LoadRows()
    End Sub

    Private Sub BuildUI()
        Text = $"Análisis de Plano (.idw) - {Path.GetFileName(_analysis.IdwPath)}"
        Width = 1180
        Height = 640
        StartPosition = FormStartPosition.CenterParent
        MinimumSize = New Size(900, 480)

        Dim root As New TableLayoutPanel With {.Dock = DockStyle.Fill, .RowCount = 4, .ColumnCount = 1, .Padding = New Padding(8)}
        root.RowStyles.Add(New RowStyle(SizeType.Absolute, 42.0!))
        root.RowStyles.Add(New RowStyle(SizeType.Absolute, 38.0!))
        root.RowStyles.Add(New RowStyle(SizeType.Percent, 100.0!))
        root.RowStyles.Add(New RowStyle(SizeType.Absolute, 44.0!))

        lblSummary = New Label With {
            .Dock = DockStyle.Fill,
            .TextAlign = ContentAlignment.MiddleLeft,
            .Font = New Font(Font.FontFamily, 9.5F, FontStyle.Bold),
            .Text = $"Archivo: {_analysis.IdwPath}   |   Hojas analizadas: {_analysis.TotalSheetsAnalyzed} ({_analysis.IndividualSheetsCount} individuales)   |   Incluidas: {_analysis.IncludedCount}   |   Faltantes: {_analysis.MissingCount}"
        }

        Dim pnlTopActions As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .WrapContents = False}
        chkShowIncluded = New CheckBox With {
            .Text = "Mostrar también piezas ya incluidas en el .idw",
            .AutoSize = True,
            .Checked = (_analysis.MissingCount = 0),
            .Margin = New Padding(3, 8, 18, 3)
        }
        btnIncludeAllMissing = New Button With {
            .Text = "Marcar todas las faltantes: Incluir (Plantilla Legal)",
            .Width = 290,
            .Height = 28,
            .Enabled = (_analysis.MissingCount > 0)
        }
        btnKeepAllExcluded = New Button With {
            .Text = "Marcar todas: Mantener excluida",
            .Width = 210,
            .Height = 28,
            .Enabled = (_analysis.MissingCount > 0)
        }
        pnlTopActions.Controls.AddRange({chkShowIncluded, btnIncludeAllMissing, btnKeepAllExcluded})

        dgCompare = New DataGridView With {
            .Dock = DockStyle.Fill,
            .AutoGenerateColumns = False,
            .AllowUserToAddRows = False,
            .AllowUserToDeleteRows = False,
            .SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            .RowTemplate = New DataGridViewRow With {.Height = 28}
        }

        Dim colStock As New DataGridViewTextBoxColumn With {.DataPropertyName = "StockNumber", .HeaderText = "Nº Almacenamiento (Stock)", .Width = 170, .ReadOnly = True}
        Dim colPart As New DataGridViewTextBoxColumn With {.DataPropertyName = "PartNumber", .HeaderText = "PartNumber", .Width = 170, .ReadOnly = True}
        Dim colMat As New DataGridViewTextBoxColumn With {.DataPropertyName = "Material", .HeaderText = "Material", .Width = 110, .ReadOnly = True}
        Dim colThk As New DataGridViewTextBoxColumn With {.DataPropertyName = "Thickness", .HeaderText = "Esp.", .Width = 60, .ReadOnly = True}
        colThk.DefaultCellStyle.Format = "N1"
        Dim colQty As New DataGridViewTextBoxColumn With {.DataPropertyName = "Quantity", .HeaderText = "Cant.", .Width = 55, .ReadOnly = True}
        Dim colStatus As New DataGridViewTextBoxColumn With {.DataPropertyName = "StatusText", .HeaderText = "Estado en .idw", .Width = 260, .ReadOnly = True}

        Dim colAction As New DataGridViewComboBoxColumn With {
            .DataPropertyName = "ActionLabel",
            .HeaderText = "Acción a aplicar",
            .Width = 300,
            .FlatStyle = FlatStyle.Flat
        }
        colAction.Items.AddRange(New Object() {
            "Mantener excluida",
            "Incluir en dibujo (Plantilla Legal)",
            "Excluir también del ensamblaje (Desactivar)",
            "Ya incluida"
        })

        dgCompare.Columns.AddRange({colStock, colPart, colMat, colThk, colQty, colStatus, colAction})
        dgCompare.DataSource = _bindingList

        Dim pnlBottom As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .FlowDirection = FlowDirection.RightToLeft, .Padding = New Padding(0, 6, 0, 0)}
        btnCancel = New Button With {.Text = "Cerrar", .Width = 110, .Height = 30, .DialogResult = DialogResult.Cancel}
        btnApply = New Button With {
            .Text = "Aplicar Acciones",
            .Width = 150,
            .Height = 30,
            .Enabled = (_analysis.MissingCount > 0)
        }
        pnlBottom.Controls.AddRange({btnCancel, btnApply})

        root.Controls.Add(lblSummary, 0, 0)
        root.Controls.Add(pnlTopActions, 0, 1)
        root.Controls.Add(dgCompare, 0, 2)
        root.Controls.Add(pnlBottom, 0, 3)
        Controls.Add(root)

        AcceptButton = btnApply
        CancelButton = btnCancel

        AddHandler chkShowIncluded.CheckedChanged, Sub() LoadRows()
        AddHandler btnIncludeAllMissing.Click, Sub() SetAllMissingAction(IdwMissingAction.IncludeInIdw)
        AddHandler btnKeepAllExcluded.Click, Sub() SetAllMissingAction(IdwMissingAction.KeepExcluded)
        AddHandler btnApply.Click, AddressOf BtnApply_Click
        AddHandler dgCompare.CellFormatting, AddressOf DgCompare_CellFormatting
        AddHandler dgCompare.CellBeginEdit, AddressOf DgCompare_CellBeginEdit
        AddHandler dgCompare.CurrentCellDirtyStateChanged, AddressOf DgCompare_CurrentCellDirtyStateChanged
        AddHandler dgCompare.DataError, Sub(s, e) e.ThrowException = False
    End Sub

    Private Sub LoadRows()
        dgCompare.SuspendLayout()
        _bindingList.Clear()
        For Each item In _analysis.Items
            If chkShowIncluded.Checked OrElse Not item.IsPresentInIndividualSheet Then
                _bindingList.Add(item)
            End If
        Next
        dgCompare.ResumeLayout()
        dgCompare.Refresh()
    End Sub

    Private Sub SetAllMissingAction(targetAction As IdwMissingAction)
        For Each item In _analysis.Items
            If Not item.IsPresentInIndividualSheet Then
                item.Action = targetAction
            End If
        Next
        dgCompare.Refresh()
    End Sub

    Private Sub DgCompare_CellFormatting(sender As Object, e As DataGridViewCellFormattingEventArgs)
        If e.RowIndex < 0 OrElse e.RowIndex >= dgCompare.Rows.Count Then Return
        Dim item = TryCast(dgCompare.Rows(e.RowIndex).DataBoundItem, IdwPartComparisonItem)
        If item Is Nothing Then Return

        If item.IsPresentInIndividualSheet Then
            e.CellStyle.BackColor = Color.FromArgb(232, 248, 236)
            e.CellStyle.ForeColor = Color.DarkGreen
        Else
            Select Case item.Action
                Case IdwMissingAction.IncludeInIdw
                    e.CellStyle.BackColor = Color.FromArgb(230, 242, 255)
                    e.CellStyle.ForeColor = Color.FromArgb(12, 60, 120)
                Case IdwMissingAction.ExcludeFromAssembly
                    e.CellStyle.BackColor = Color.FromArgb(255, 232, 232)
                    e.CellStyle.ForeColor = Color.DarkRed
                Case Else
                    e.CellStyle.BackColor = Color.FromArgb(255, 248, 228)
                    e.CellStyle.ForeColor = Color.FromArgb(120, 75, 0)
            End Select
        End If
    End Sub

    Private Sub DgCompare_CellBeginEdit(sender As Object, e As DataGridViewCellCancelEventArgs)
        If e.RowIndex < 0 OrElse e.RowIndex >= dgCompare.Rows.Count Then Return
        Dim item = TryCast(dgCompare.Rows(e.RowIndex).DataBoundItem, IdwPartComparisonItem)
        If item IsNot Nothing AndAlso item.IsPresentInIndividualSheet Then
            e.Cancel = True
        End If
    End Sub

    Private Sub DgCompare_CurrentCellDirtyStateChanged(sender As Object, e As EventArgs)
        If dgCompare.IsCurrentCellDirty Then
            dgCompare.CommitEdit(DataGridViewDataErrorContexts.Commit)
            dgCompare.InvalidateRow(dgCompare.CurrentCell.RowIndex)
        End If
    End Sub

    Private Sub BtnApply_Click(sender As Object, e As EventArgs)
        If dgCompare.IsCurrentCellInEditMode Then
            dgCompare.EndEdit()
        End If

        Dim includeCount = _analysis.Items.Where(Function(x) Not x.IsPresentInIndividualSheet AndAlso x.Action = IdwMissingAction.IncludeInIdw).Count()
        Dim suppressCount = _analysis.Items.Where(Function(x) Not x.IsPresentInIndividualSheet AndAlso x.Action = IdwMissingAction.ExcludeFromAssembly).Count()

        If includeCount = 0 AndAlso suppressCount = 0 Then
            MessageBox.Show("No seleccionaste ninguna pieza para incluir en el .idw ni para desactivar del ensamblaje. Todas las faltantes permanecerán excluidas.", "Sin cambios pendientes", MessageBoxButtons.OK, MessageBoxIcon.Information)
            DialogResult = DialogResult.Cancel
            Return
        End If

        DialogResult = DialogResult.OK
    End Sub
End Class
