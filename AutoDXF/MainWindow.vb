Imports System.Collections.Generic
Imports System.ComponentModel
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Inv = Inventor

Public Class MainWindow
    Inherits Form

    Private dgParts As DataGridView
    Private btnFindParts As Button
    Private btnGenerateFlat As Button
    Private btnAutoFlip As Button
    Private btnAnalyzeIdw As Button
    Private btnExport As Button
    Private btnExportDwg As Button
    Private btnExportWord As Button
    Private btnSettings As Button
    Private progBar As ProgressBar
    Private lblStatus As Label

    Private ReadOnly _inventor As Inv.Application
    Private ReadOnly _service As InventorService

    Private _masterPartsList As New List(Of SheetMetalPart)()
    Private _displayList As New BindingList(Of SheetMetalPart)()

    Private _sortAscending As Boolean = True
    Private _lastSortedColumn As String = ""
    Private _tempFolder As String
    Private _calculatedProjectCortesFolder As String = ""

    Public Sub New(inventor As Inv.Application)
        _inventor = inventor
        _service = New InventorService(inventor)

        _tempFolder = Path.Combine(Path.GetTempPath(), "AutoDXF", Guid.NewGuid().ToString())
        Directory.CreateDirectory(_tempFolder)

        BuildUI()
        WireEvents()
    End Sub

    Private Sub BuildUI()
        Text = "AutoDXF Export Pro"
        Width = 1450
        Height = 700
        StartPosition = FormStartPosition.CenterScreen

        Dim table As New TableLayoutPanel With {.Dock = DockStyle.Fill, .RowCount = 4, .ColumnCount = 1}
        table.RowStyles.Add(New RowStyle(SizeType.Absolute, 50.0!))
        table.RowStyles.Add(New RowStyle(SizeType.Percent, 100.0!))
        table.RowStyles.Add(New RowStyle(SizeType.Absolute, 40.0!))
        table.RowStyles.Add(New RowStyle(SizeType.Absolute, 30.0!))

        Dim pnlButtons As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .Padding = New Padding(5)}
        btnFindParts = New Button With {.Text = "Buscar Piezas", .Width = 120, .Height = 30}
        btnGenerateFlat = New Button With {.Text = "Generar Desarrollos", .Width = 130, .Height = 30, .Enabled = False}
        btnAutoFlip = New Button With {.Text = "Alinear Bordes", .Width = 120, .Height = 30, .Enabled = False}
        btnAnalyzeIdw = New Button With {.Text = "Analizar Plano (.idw)", .Width = 145, .Height = 30, .Enabled = False}
        btnSettings = New Button With {.Text = "Configuración", .Width = 100, .Height = 30}
        pnlButtons.Controls.AddRange({btnFindParts, btnGenerateFlat, btnAutoFlip, btnAnalyzeIdw, btnSettings})

        dgParts = New DataGridView With {
            .Dock = DockStyle.Fill,
            .AutoGenerateColumns = False,
            .AllowUserToAddRows = False,
            .SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            .RowTemplate = New DataGridViewRow With {.Height = 28}
        }

        Dim colSel As New DataGridViewCheckBoxColumn With {.DataPropertyName = "IsSelected", .HeaderText = "Sel", .Width = 40}
        Dim colStock As New DataGridViewTextBoxColumn With {.DataPropertyName = "StockNumber", .HeaderText = "Nombre Almacenamiento (Stock) ↕", .Width = 220, .ReadOnly = True, .SortMode = DataGridViewColumnSortMode.Programmatic}
        Dim colModelState As New DataGridViewTextBoxColumn With {.DataPropertyName = "ModelStateName", .HeaderText = "Estado Modelo ↕", .Width = 130, .ReadOnly = True, .SortMode = DataGridViewColumnSortMode.Programmatic}
        Dim colPartNum As New DataGridViewTextBoxColumn With {.DataPropertyName = "PartNumber", .HeaderText = "PartNumber ↕", .Width = 140, .ReadOnly = True, .SortMode = DataGridViewColumnSortMode.Programmatic}
        Dim colDesc As New DataGridViewTextBoxColumn With {.DataPropertyName = "Description", .HeaderText = "Descripción ↕", .Width = 180, .ReadOnly = True, .SortMode = DataGridViewColumnSortMode.Programmatic}
        Dim colMat As New DataGridViewTextBoxColumn With {.DataPropertyName = "Material", .HeaderText = "Material ↕", .Width = 110, .ReadOnly = True, .SortMode = DataGridViewColumnSortMode.Programmatic}
        Dim colThk As New DataGridViewTextBoxColumn With {.DataPropertyName = "Thickness", .HeaderText = "Espesor ↕", .Width = 70, .ReadOnly = True, .SortMode = DataGridViewColumnSortMode.Programmatic}
        colThk.DefaultCellStyle.Format = "N1"
        Dim colQty As New DataGridViewTextBoxColumn With {.DataPropertyName = "Quantity", .HeaderText = "Cant. ↕", .Width = 60, .ReadOnly = True, .SortMode = DataGridViewColumnSortMode.Programmatic}
        Dim colQtyDer As New DataGridViewTextBoxColumn With {.DataPropertyName = "CantidadDerecha", .HeaderText = "Cant. Derecha ↕", .Width = 100, .ReadOnly = True, .SortMode = DataGridViewColumnSortMode.Programmatic}
        Dim colQtyIzq As New DataGridViewTextBoxColumn With {.DataPropertyName = "CantidadIzquierda", .HeaderText = "Cant. Izquierda ↕", .Width = 100, .ReadOnly = True, .SortMode = DataGridViewColumnSortMode.Programmatic}
        Dim colMir As New DataGridViewCheckBoxColumn With {.DataPropertyName = "Espejado", .HeaderText = "Espejado", .Width = 75, .ReadOnly = False}
        Dim colWarn As New DataGridViewTextBoxColumn With {.DataPropertyName = "WarningMessage", .HeaderText = "Advertencias", .Width = 280, .ReadOnly = True}
        colWarn.DefaultCellStyle.ForeColor = Color.DarkRed

        dgParts.Columns.AddRange({colSel, colStock, colModelState, colPartNum, colDesc, colMat, colThk, colQty, colQtyDer, colQtyIzq, colMir, colWarn})

        Dim pnlExport As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .Padding = New Padding(5), .FlowDirection = FlowDirection.RightToLeft}
        btnExport = New Button With {.Text = "Exportar DXF", .Width = 120, .Height = 30, .Enabled = False}
        btnExportDwg = New Button With {.Text = "Generar CORTE (DWG/IDW)", .Width = 175, .Height = 30, .Enabled = False}
        btnExportWord = New Button With {.Text = "Reporte Word", .Width = 120, .Height = 30, .Enabled = False}
        pnlExport.Controls.AddRange({btnExport, btnExportDwg, btnExportWord})

        progBar = New ProgressBar With {.Dock = DockStyle.Fill, .Style = ProgressBarStyle.Marquee, .Visible = False}
        lblStatus = New Label With {.Text = "Listo", .Dock = DockStyle.Fill, .TextAlign = ContentAlignment.MiddleLeft}

        Dim tableStatus As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 2}
        tableStatus.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 30.0!))
        tableStatus.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 70.0!))
        tableStatus.Controls.Add(progBar, 0, 0)
        tableStatus.Controls.Add(lblStatus, 1, 0)

        table.Controls.Add(pnlButtons, 0, 0)
        table.Controls.Add(dgParts, 0, 1)
        table.Controls.Add(pnlExport, 0, 2)
        table.Controls.Add(tableStatus, 0, 3)
        Controls.Add(table)

        dgParts.DataSource = _displayList
    End Sub

    Private Sub WireEvents()
        AddHandler btnFindParts.Click, AddressOf BtnFindParts_Click
        AddHandler btnGenerateFlat.Click, AddressOf BtnGenerateFlat_Click
        AddHandler btnAutoFlip.Click, AddressOf BtnAutoFlip_Click
        AddHandler btnAnalyzeIdw.Click, AddressOf BtnAnalyzeIdw_Click
        AddHandler btnExport.Click, AddressOf BtnExport_Click
        AddHandler btnExportDwg.Click, AddressOf BtnExportDwg_Click
        AddHandler btnExportWord.Click, AddressOf BtnExportWord_Click
        AddHandler btnSettings.Click, AddressOf BtnSettings_Click
        AddHandler dgParts.CellFormatting, AddressOf DgParts_CellFormatting
        AddHandler dgParts.CellClick, AddressOf DgParts_CellClick
        AddHandler dgParts.ColumnHeaderMouseClick, AddressOf DgParts_ColumnHeaderMouseClick
        AddHandler dgParts.CurrentCellDirtyStateChanged, AddressOf DgParts_CurrentCellDirtyStateChanged
        AddHandler dgParts.CellValueChanged, AddressOf DgParts_CellValueChanged
        AddHandler Me.FormClosing, AddressOf Window_Closing
    End Sub

    Private Sub DgParts_CellFormatting(sender As Object, e As DataGridViewCellFormattingEventArgs)
        If e.RowIndex < 0 OrElse e.RowIndex >= dgParts.Rows.Count Then Return

        Dim part As SheetMetalPart = TryCast(dgParts.Rows(e.RowIndex).DataBoundItem, SheetMetalPart)
        If part Is Nothing Then Return

        ' Resaltar estados de modelo que no son primary
        If part.IsModelState Then
            e.CellStyle.BackColor = Color.FromArgb(230, 245, 255)
            e.CellStyle.Font = New Font(dgParts.Font, FontStyle.Italic)
        End If

        If Not part.IsMaster Then
            e.CellStyle.BackColor = Color.FromArgb(245, 245, 250)
            e.CellStyle.ForeColor = Color.DimGray
        End If

        If part.HasAnyWarning Then
            e.CellStyle.BackColor = Color.LightYellow
            e.CellStyle.ForeColor = Color.DarkRed
        End If

        If e.ColumnIndex = 1 Then
            If part.IsMaster Then
                If part.ChildParts.Count > 0 Then
                    Dim prefix = If(part.IsExpanded, "[-]  ", "[+]  ")
                    e.Value = prefix & part.StockNumber
                    e.FormattingApplied = True
                End If
            Else
                e.Value = "      └─ " & part.StockNumber
                e.FormattingApplied = True
            End If
        End If
    End Sub

    Private Sub DgParts_CellClick(sender As Object, e As DataGridViewCellEventArgs)
        If e.RowIndex < 0 Or e.ColumnIndex <> 1 Then Return

        Dim part As SheetMetalPart = TryCast(dgParts.Rows(e.RowIndex).DataBoundItem, SheetMetalPart)
        If part IsNot Nothing AndAlso part.IsMaster AndAlso part.ChildParts.Count > 0 Then
            part.IsExpanded = Not part.IsExpanded
            RefreshDisplayList()
        End If
    End Sub

    Private Sub DgParts_ColumnHeaderMouseClick(sender As Object, e As DataGridViewCellMouseEventArgs)
        Dim clickedColumn = dgParts.Columns(e.ColumnIndex)
        If clickedColumn.SortMode = DataGridViewColumnSortMode.NotSortable Then Return

        Dim propName = clickedColumn.DataPropertyName
        If String.IsNullOrEmpty(propName) Then Return

        If _lastSortedColumn = propName Then
            _sortAscending = Not _sortAscending
        Else
            _sortAscending = True
            _lastSortedColumn = propName
        End If

        Select Case propName
            Case "StockNumber"
                _masterPartsList = If(_sortAscending, _masterPartsList.OrderBy(Function(x) x.StockNumber).ToList(), _masterPartsList.OrderByDescending(Function(x) x.StockNumber).ToList())
            Case "ModelStateName"
                _masterPartsList = If(_sortAscending, _masterPartsList.OrderBy(Function(x) x.ModelStateName).ToList(), _masterPartsList.OrderByDescending(Function(x) x.ModelStateName).ToList())
            Case "PartNumber"
                _masterPartsList = If(_sortAscending, _masterPartsList.OrderBy(Function(x) x.PartNumber).ToList(), _masterPartsList.OrderByDescending(Function(x) x.PartNumber).ToList())
            Case "Description"
                _masterPartsList = If(_sortAscending, _masterPartsList.OrderBy(Function(x) x.Description).ToList(), _masterPartsList.OrderByDescending(Function(x) x.Description).ToList())
            Case "Material"
                _masterPartsList = If(_sortAscending, _masterPartsList.OrderBy(Function(x) x.Material).ToList(), _masterPartsList.OrderByDescending(Function(x) x.Material).ToList())
            Case "Thickness"
                _masterPartsList = If(_sortAscending, _masterPartsList.OrderBy(Function(x) x.Thickness).ToList(), _masterPartsList.OrderByDescending(Function(x) x.Thickness).ToList())
            Case "Quantity"
                _masterPartsList = If(_sortAscending, _masterPartsList.OrderBy(Function(x) x.Quantity).ToList(), _masterPartsList.OrderByDescending(Function(x) x.Quantity).ToList())
            Case "CantidadDerecha"
                _masterPartsList = If(_sortAscending, _masterPartsList.OrderBy(Function(x) x.CantidadDerecha).ToList(), _masterPartsList.OrderByDescending(Function(x) x.CantidadDerecha).ToList())
            Case "CantidadIzquierda"
                _masterPartsList = If(_sortAscending, _masterPartsList.OrderBy(Function(x) x.CantidadIzquierda).ToList(), _masterPartsList.OrderByDescending(Function(x) x.CantidadIzquierda).ToList())
        End Select

        RefreshDisplayList()
        clickedColumn.HeaderCell.SortGlyphDirection = If(_sortAscending, SortOrder.Ascending, SortOrder.Descending)
    End Sub

    Private Sub RefreshDisplayList()
        dgParts.SuspendLayout()
        _displayList.Clear()

        For Each master In _masterPartsList
            _displayList.Add(master)
            If master.IsExpanded Then
                For Each child In master.ChildParts
                    _displayList.Add(child)
                Next
            End If
        Next

        dgParts.ResumeLayout()
        dgParts.Refresh()
    End Sub

    Private Sub BtnFindParts_Click(sender As Object, e As EventArgs)
        btnFindParts.Enabled = False
        lblStatus.Text = "Buscando piezas de chapa en el Proyecto Activo..."
        _masterPartsList.Clear()
        Application.DoEvents()

        Try
            Logger.Clear()
            Logger.Write("=== INICIO Buscar Piezas ===")

            Dim activeProject As Inv.DesignProject = _inventor.DesignProjectManager.ActiveDesignProject

            If activeProject IsNot Nothing AndAlso Not String.IsNullOrEmpty(activeProject.FullFileName) Then
                Dim projectFolder = System.IO.Path.GetDirectoryName(activeProject.FullFileName)
                _calculatedProjectCortesFolder = System.IO.Path.Combine(projectFolder, "03 - CORTES")
            Else
                Dim asmDoc = _service.GetActiveAssembly()
                If asmDoc IsNot Nothing AndAlso Not String.IsNullOrEmpty(asmDoc.FullFileName) Then
                    Dim asmFolder = System.IO.Path.GetDirectoryName(asmDoc.FullFileName)
                    _calculatedProjectCortesFolder = System.IO.Path.Combine(asmFolder, "03 - CORTES")
                Else
                    _calculatedProjectCortesFolder = ""
                End If
            End If

            If Not String.IsNullOrEmpty(_calculatedProjectCortesFolder) Then
                _service.Exporter.Settings.OutputFolder = _calculatedProjectCortesFolder
            End If

            ' IMPORTANTE: Los llamados COM a Inventor deben ejecutarse en el hilo STA principal (no Task.Run)
            Dim parts = _service.FindAllSheetMetalParts()
            _masterPartsList = parts
            RefreshDisplayList()

            If _masterPartsList.Count = 0 Then
                lblStatus.Text = $"Encontradas 0 piezas principales de chapa. ({_service.LastScanSummary})"
            Else
                lblStatus.Text = $"Encontradas {_masterPartsList.Count} piezas principales de chapa."
            End If

            btnGenerateFlat.Enabled = (_masterPartsList.Count > 0)
            btnExport.Enabled = (_masterPartsList.Count > 0)
            btnExportDwg.Enabled = (_masterPartsList.Count > 0)
            btnExportWord.Enabled = (_masterPartsList.Count > 0)
            btnAutoFlip.Enabled = (_masterPartsList.Count > 0)
            btnAnalyzeIdw.Enabled = (_masterPartsList.Count > 0)

        Catch ex As Exception
            Logger.Write($"ERROR en BtnFindParts: {ex.Message}")
            MessageBox.Show(ex.Message, "Error de inicialización", MessageBoxButtons.OK, MessageBoxIcon.Error)
            lblStatus.Text = "Error buscando piezas"
        Finally
            btnFindParts.Enabled = True
        End Try
    End Sub

    Private Sub BtnGenerateFlat_Click(sender As Object, e As EventArgs)
        Dim selectedParts = GetSelectedParts()

        If selectedParts.Count = 0 Then
            MessageBox.Show("No hay ninguna pieza tildada en la columna 'Sel' para generar desarrollos.", "Atención", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If

        btnGenerateFlat.Enabled = False
        progBar.Visible = True
        lblStatus.Text = "Generando flat patterns..."
        Application.DoEvents()

        Try
            _service.GenerateFlatPatterns(selectedParts)
            _service.GeneratePreviews(selectedParts, _tempFolder)

            dgParts.Refresh()
            lblStatus.Text = "Flat patterns generados"

        Catch ex As Exception
            MessageBox.Show(ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            progBar.Visible = False
            btnGenerateFlat.Enabled = True
        End Try
    End Sub

    Private Sub BtnAutoFlip_Click(sender As Object, e As EventArgs)
        Dim selectedParts = GetSelectedParts()
        If selectedParts.Count = 0 Then
            MessageBox.Show("No hay ninguna pieza tildada en la columna 'Sel' para revisar.", "Atención", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If

        btnAutoFlip.Enabled = False
        progBar.Visible = True
        lblStatus.Text = "Revisando y alineando desarrollos de simetrías..."
        Application.DoEvents()

        Try
            Dim summary As String = _service.AutoFlipFlatPatterns(selectedParts)
            dgParts.Refresh()
            lblStatus.Text = summary
            MessageBox.Show(summary, "Alinear Bordes - Simetrías", MessageBoxButtons.OK, MessageBoxIcon.Information)
        Catch ex As Exception
            Logger.Write($"ERROR en BtnAutoFlip: {ex.Message}")
            MessageBox.Show(ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
            lblStatus.Text = "Error alineando bordes"
        Finally
            progBar.Visible = False
            btnAutoFlip.Enabled = True
        End Try
    End Sub

    Private Sub BtnExport_Click(sender As Object, e As EventArgs)
        Dim selectedParts = GetSelectedParts()

        If selectedParts.Count = 0 Then
            MessageBox.Show("No hay ninguna pieza tildada en la columna 'Sel' para exportar.", "Atención", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If

        If String.IsNullOrEmpty(_service.Exporter.Settings.OutputFolder) Then
            Using fbd As New FolderBrowserDialog()
                fbd.Description = "Seleccionar carpeta de destino para los DXF"
                If fbd.ShowDialog() = DialogResult.OK Then
                    _service.Exporter.Settings.OutputFolder = fbd.SelectedPath
                Else
                    lblStatus.Text = "Exportación cancelada"
                    Return
                End If
            End Using
        End If

        btnExport.Enabled = False
        progBar.Visible = True
        lblStatus.Text = "Exportando a DXF..."
        Application.DoEvents()
        Dim exportedCount As Integer = 0

        Try
            Logger.Clear()
            Logger.Write("========== INICIO EXPORTACION ==========")
            Logger.Write($"Total piezas seleccionadas: {selectedParts.Count}")
            Logger.Write($"Carpeta destino base: {_service.Exporter.Settings.OutputFolder}")

            For Each part In selectedParts
                Logger.Write($"--- Procesando: {part.FileName} | Estado: {part.ModelStateName} ---")

                Try
                    Dim folder = _service.Exporter.GetOutputFolder(part)
                    Logger.Write($"  Carpeta subdirectorio: {folder}")

                    If part.Espejado Then
                        Dim fileNameDer = _service.Exporter.GenerateFileName(part, "_DER")
                        Dim fullPathDer = System.IO.Path.Combine(folder, fileNameDer)
                        Logger.Write($"  Exportando DER: {fullPathDer}")
                        _service.Exporter.ExportToDxf(part, fullPathDer, mirror:=False)
                        exportedCount += 1

                        Dim fileNameIzq = _service.Exporter.GenerateFileName(part, "_IZQ")
                        Dim fullPathIzq = System.IO.Path.Combine(folder, fileNameIzq)
                        Logger.Write($"  Exportando IZQ: {fullPathIzq}")
                        _service.Exporter.ExportToDxf(part, fullPathIzq, mirror:=True)
                        exportedCount += 1
                    Else
                        Dim fileName = _service.Exporter.GenerateFileName(part)
                        Dim fullPath = System.IO.Path.Combine(folder, fileName)
                        Logger.Write($"  Ruta completa estándar: {fullPath}")
                        _service.Exporter.ExportToDxf(part, fullPath, mirror:=False)
                        exportedCount += 1
                    End If

                Catch ex As Exception
                    Logger.Write($"  ERROR exportando {part.FileName}: {ex.Message}")
                End Try
            Next
            Logger.Write($"========== FIN EXPORTACION: {exportedCount} archivos generados ==========")

            lblStatus.Text = $"Generados {exportedCount} archivos DXF."

            Dim result = MessageBox.Show(
                $"Generados {exportedCount} archivos DXF.{Environment.NewLine}¿Deseas abrir la carpeta de destino ahora?",
                "Exportación Completada",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information)

            If result = DialogResult.Yes AndAlso Directory.Exists(_service.Exporter.Settings.OutputFolder) Then
                System.Diagnostics.Process.Start("explorer.exe", _service.Exporter.Settings.OutputFolder)
            End If

            Me.Close()

        Catch ex As Exception
            MessageBox.Show($"Error durante la exportación: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
            lblStatus.Text = "Error en la exportación."
        Finally
            progBar.Visible = False
            btnExport.Enabled = True
        End Try
    End Sub

    Private Async Sub BtnExportWord_Click(sender As Object, e As EventArgs)
        Dim selectedParts = GetSelectedParts()
        If selectedParts.Count = 0 Then
            MessageBox.Show("No hay ninguna pieza tildada en la columna 'Sel' para el reporte.", "Atención", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If

        btnExportWord.Enabled = False
        lblStatus.Text = "Generando reporte Word..."

        Try
            Dim dialog = New SaveFileDialog With {
                .Filter = "Word Document (*.docx)|*.docx",
                .FileName = "SheetMetalReport.docx"
            }

            If dialog.ShowDialog() = DialogResult.OK Then
                Dim generator = New WordReportGenerator()
                Await Task.Run(Sub()
                                   generator.GenerateReport(dialog.FileName, selectedParts)
                               End Sub)
                MessageBox.Show("Reporte generado correctamente", "Éxito", MessageBoxButtons.OK, MessageBoxIcon.Information)
            End If
        Catch ex As Exception
            MessageBox.Show(ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            btnExportWord.Enabled = True
            lblStatus.Text = "Listo"
        End Try
    End Sub

    Private Sub BtnAnalyzeIdw_Click(sender As Object, e As EventArgs)
        If _masterPartsList.Count = 0 Then
            MessageBox.Show("Primero ejecutá 'Buscar Piezas' para analizar el ensamblaje.", "Atención", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If

        Dim initialDir As String = GetInitialDrawingBrowseFolder()
        Using ofd As New OpenFileDialog() With {
            .Title = "Seleccionar archivo de dibujo (.idw) para analizar",
            .Filter = "Inventor Drawing (*.idw)|*.idw",
            .InitialDirectory = initialDir
        }
            If ofd.ShowDialog(Me) <> DialogResult.OK Then Return

            Dim idwPath As String = ofd.FileName
            Dim analysis As IdwAnalysisResult = Nothing

            btnAnalyzeIdw.Enabled = False
            progBar.Visible = True
            lblStatus.Text = $"Analizando hojas individuales en {Path.GetFileName(idwPath)}..."
            Application.DoEvents()

            Try
                analysis = _service.AnalyzeIdwCoverage(idwPath, _masterPartsList)
            Catch ex As Exception
                Logger.Write($"ERROR en BtnAnalyzeIdw (análisis): {ex.Message}")
                MessageBox.Show(ex.Message, "Error analizando plano .idw", MessageBoxButtons.OK, MessageBoxIcon.Error)
                lblStatus.Text = "Error analizando plano .idw"
                progBar.Visible = False
                btnAnalyzeIdw.Enabled = True
                Return
            Finally
                progBar.Visible = False
            End Try

            Try
                Using cmpDlg As New IdwComparisonDialog(analysis)
                    lblStatus.Text = $"Análisis .idw listo: {analysis.IncludedCount} incluidas, {analysis.MissingCount} faltantes."
                    If cmpDlg.ShowDialog(Me) = DialogResult.OK Then
                        progBar.Visible = True
                        lblStatus.Text = "Aplicando acciones en ensamblaje y plano .idw..."
                        Application.DoEvents()

                        Dim applyResult = _service.ApplyIdwComparisonActions(idwPath, cmpDlg.Items)

                        If applyResult.SuppressedParts.Count > 0 Then
                            Dim suppressedIds As New HashSet(Of String)(applyResult.SuppressedParts.Select(Function(p) p.UniqueId))
                            _masterPartsList.RemoveAll(Function(p) suppressedIds.Contains(p.UniqueId))
                            RefreshDisplayList()
                        End If

                        lblStatus.Text = applyResult.SummaryMessage
                        MessageBox.Show(applyResult.SummaryMessage, "Acciones aplicadas", MessageBoxButtons.OK, MessageBoxIcon.Information)

                        If applyResult.SheetsCreated > 0 Then
                            _service.BringDrawingToFront(idwPath)
                        End If
                    End If
                End Using
            Catch exApply As Exception
                Logger.Write($"ERROR en BtnAnalyzeIdw (aplicar): {exApply.Message}")
                MessageBox.Show(exApply.Message, "Error aplicando cambios", MessageBoxButtons.OK, MessageBoxIcon.Error)
                lblStatus.Text = "Error aplicando acciones en .idw"
            Finally
                progBar.Visible = False
                btnAnalyzeIdw.Enabled = (_masterPartsList.Count > 0)
            End Try
        End Using
    End Sub

    Private Sub BtnExportDwg_Click(sender As Object, e As EventArgs)
        Dim selectedParts = GetSelectedParts()
        If selectedParts.Count = 0 Then
            MessageBox.Show("No hay ninguna pieza tildada en la columna 'Sel' para generar la hoja CORTE.", "Atención", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If

        Dim targetMode As CorteTargetMode
        Using destDlg As New CorteDestinationDialog()
            If destDlg.ShowDialog(Me) <> DialogResult.OK Then Return
            targetMode = destDlg.SelectedMode
        End Using

        Dim defaultName = "CORTE_Tabla_Chapas.dwg"
        Dim projectCode = "OT-00000"
        Try
            Dim asmDoc = _service.GetActiveAssembly()
            If asmDoc IsNot Nothing Then
                Dim fileBase = Path.GetFileNameWithoutExtension(asmDoc.FullFileName)
                defaultName = $"{fileBase}_CORTE.dwg"
                Try
                    Dim projProp = asmDoc.PropertySets.Item("Design Tracking Properties").Item("Project").Value?.ToString()
                    projectCode = If(Not String.IsNullOrWhiteSpace(projProp), projProp.Trim(), fileBase)
                Catch
                    projectCode = fileBase
                End Try
            End If
        Catch
        End Try

        If targetMode = CorteTargetMode.NewStandaloneDwg Then
            Using dialog As New SaveFileDialog With {
                .Filter = "Inventor Drawing (*.dwg)|*.dwg",
                .FileName = defaultName,
                .InitialDirectory = GetInitialDrawingBrowseFolder()
            }
                If dialog.ShowDialog(Me) <> DialogResult.OK Then Return

                btnExportDwg.Enabled = False
                progBar.Visible = True
                lblStatus.Text = "Generando plano DWG (hoja CORTE 1:1)..."
                Application.DoEvents()

                Try
                    Dim targetPath = dialog.FileName
                    _service.GenerateCorteDwg(targetPath, selectedParts, projectCode, 1)
                    lblStatus.Text = $"DWG generado: {Path.GetFileName(targetPath)}"
                    MessageBox.Show($"Plano DWG generado correctamente en:{Environment.NewLine}{targetPath}", "Éxito", MessageBoxButtons.OK, MessageBoxIcon.Information)
                Catch ex As Exception
                    Logger.Write($"ERROR en BtnExportDwg (.DWG): {ex.Message}")
                    MessageBox.Show(ex.Message, "Error generando DWG", MessageBoxButtons.OK, MessageBoxIcon.Error)
                    lblStatus.Text = "Error generando DWG"
                Finally
                    progBar.Visible = False
                    btnExportDwg.Enabled = True
                End Try
            End Using
        Else
            Using ofd As New OpenFileDialog With {
                .Title = "Seleccionar plano .idw donde anexar la hoja CORTE",
                .Filter = "Inventor Drawing (*.idw)|*.idw",
                .InitialDirectory = GetInitialDrawingBrowseFolder()
            }
                If ofd.ShowDialog(Me) <> DialogResult.OK Then Return

                Dim targetIdwPath = ofd.FileName
                Dim replaceExisting As Boolean = True

                btnExportDwg.Enabled = False
                progBar.Visible = True
                lblStatus.Text = $"Verificando hoja CORTE en {Path.GetFileName(targetIdwPath)}..."
                Application.DoEvents()

                Try
                    If _service.HasCorteSheetInIdw(targetIdwPath) Then
                        progBar.Visible = False
                        Dim ans = MessageBox.Show(
                            $"El archivo '{Path.GetFileName(targetIdwPath)}' ya contiene una hoja 'CORTE'.{Environment.NewLine}¿Deseás reemplazarla con la nueva tabla de corte?{Environment.NewLine}(Seleccioná 'No' para crear una nueva hoja aparte como 'CORTE (2)' o 'Cancelar' para abortar.)",
                            "Hoja CORTE existente",
                            MessageBoxButtons.YesNoCancel,
                            MessageBoxIcon.Question)
                        If ans = DialogResult.Cancel Then
                            lblStatus.Text = "Anexado de hoja CORTE cancelado."
                            Return
                        End If
                        replaceExisting = (ans = DialogResult.Yes)
                        progBar.Visible = True
                    End If

                    lblStatus.Text = $"Anexando hoja CORTE 1:1 en {Path.GetFileName(targetIdwPath)}..."
                    Application.DoEvents()

                    _service.AppendCorteToIdw(targetIdwPath, selectedParts, projectCode, 1, replaceExisting)
                    lblStatus.Text = $"Hoja CORTE anexada en: {Path.GetFileName(targetIdwPath)}"
                    MessageBox.Show($"Hoja CORTE anexada correctamente en:{Environment.NewLine}{targetIdwPath}", "Éxito", MessageBoxButtons.OK, MessageBoxIcon.Information)
                Catch ex As Exception
                    Logger.Write($"ERROR en BtnExportDwg (.IDW): {ex.Message}")
                    MessageBox.Show(ex.Message, "Error anexando hoja CORTE al .idw", MessageBoxButtons.OK, MessageBoxIcon.Error)
                    lblStatus.Text = "Error anexando hoja CORTE"
                Finally
                    progBar.Visible = False
                    btnExportDwg.Enabled = True
                End Try
            End Using
        End If
    End Sub

    Private Function GetInitialDrawingBrowseFolder() As String
        Try
            Dim asmDoc = _service.GetActiveAssembly()
            If asmDoc IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(asmDoc.FullFileName) Then
                Dim dir = Path.GetDirectoryName(asmDoc.FullFileName)
                If Directory.Exists(dir) Then Return dir
            End If
        Catch
        End Try
        Try
            Dim activeProject As Inv.DesignProject = _inventor.DesignProjectManager.ActiveDesignProject
            If activeProject IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(activeProject.FullFileName) Then
                Dim dir = Path.GetDirectoryName(activeProject.FullFileName)
                If Directory.Exists(dir) Then Return dir
            End If
        Catch
        End Try
        Return ""
    End Function

    Private Sub BtnSettings_Click(sender As Object, e As EventArgs)
        Dim frm = New Form With {.Text = "Settings", .Width = 600, .Height = 400, .StartPosition = FormStartPosition.CenterParent}
        frm.ShowDialog(Me)
    End Sub

    Private Function GetSelectedParts() As List(Of SheetMetalPart)
        Dim selected As New List(Of SheetMetalPart)()
        Dim addedIds As New HashSet(Of String)()

        For Each master In _masterPartsList
            If master.IsSelected Then
                If Not addedIds.Contains(master.UniqueId) Then
                    selected.Add(master)
                    addedIds.Add(master.UniqueId)
                End If

                For Each child In master.ChildParts
                    If Not addedIds.Contains(child.UniqueId) Then
                        selected.Add(child)
                        addedIds.Add(child.UniqueId)
                    End If
                Next
            End If
        Next

        Return selected
    End Function

    Private Sub DgParts_CurrentCellDirtyStateChanged(sender As Object, e As EventArgs)
        If dgParts.IsCurrentCellDirty AndAlso dgParts.CurrentCell IsNot Nothing Then
            Dim prop = dgParts.Columns(dgParts.CurrentCell.ColumnIndex).DataPropertyName
            If prop = "IsSelected" OrElse prop = "Espejado" Then
                dgParts.CommitEdit(DataGridViewDataErrorContexts.Commit)
            End If
        End If
    End Sub

    Private Sub DgParts_CellValueChanged(sender As Object, e As DataGridViewCellEventArgs)
        If e.RowIndex < 0 OrElse e.ColumnIndex < 0 OrElse e.RowIndex >= dgParts.Rows.Count Then Return
        If dgParts.Columns(e.ColumnIndex).DataPropertyName <> "Espejado" Then Return

        Dim part As SheetMetalPart = TryCast(dgParts.Rows(e.RowIndex).DataBoundItem, SheetMetalPart)
        If part Is Nothing Then Return

        part.UpdateWarnings()
        dgParts.InvalidateRow(e.RowIndex)
    End Sub

    Private Sub Window_Closing(sender As Object, e As FormClosingEventArgs)
        Try
            If Directory.Exists(_tempFolder) Then Directory.Delete(_tempFolder, True)
        Catch
        End Try
    End Sub
End Class
