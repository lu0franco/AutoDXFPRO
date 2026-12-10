import { useEffect, useMemo, useState } from 'react';
import JSZip from 'jszip';
import {
  AlignHorizontalJustifyStart,
  Code2,
  FileSpreadsheet,
  FileText,
  FolderOutput,
  Layers,
  LayoutGrid,
  Plus,
  Search,
  Settings,
  Terminal,
} from 'lucide-react';
import { SAMPLE_ASSEMBLY_OCCURRENCES } from './data/sampleAssembly';
import { DxfExporter } from './engine/DxfExporter';
import { Logger } from './engine/Logger';
import { RawPartOccurrence, SheetMetalDetector } from './engine/SheetMetalDetector';
import { WordReportGenerator } from './engine/WordReportGenerator';
import { ExportSettings, LogEntry, SheetMetalPart } from './models/types';
import { AddPartModal } from './components/AddPartModal';
import { CorteMatrixModal } from './components/CorteMatrixPanel';
import { DxfInspectorPanel } from './components/DxfInspectorPanel';
import { SettingsModal } from './components/SettingsModal';
import { VbSourcePanel } from './components/VbSourcePanel';

type SortableColumn =
  | 'stockNumber'
  | 'modelStateName'
  | 'partNumber'
  | 'description'
  | 'material'
  | 'thickness'
  | 'quantity';

export function App() {
  const [occurrences, setOccurrences] = useState<RawPartOccurrence[]>(
    SAMPLE_ASSEMBLY_OCCURRENCES,
  );
  const [masterParts, setMasterParts] = useState<SheetMetalPart[]>([]);
  const [settings, setSettings] = useState<ExportSettings>(() =>
    DxfExporter.defaultSettings(),
  );
  const [statusText, setStatusText] = useState('Listo');
  const [progress, setProgress] = useState<number | null>(null);
  const [selectedUniqueId, setSelectedUniqueId] = useState<string | null>(null);
  const [activeTab, setActiveTab] = useState<'preview' | 'vb' | 'log'>('preview');
  const [sortCol, setSortCol] = useState<SortableColumn | null>(null);
  const [sortAsc, setSortAsc] = useState(true);
  const [showSettings, setShowSettings] = useState(false);
  const [showAddPart, setShowAddPart] = useState(false);
  const [showCorteModal, setShowCorteModal] = useState(false);
  const [logs, setLogs] = useState<LogEntry[]>([]);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    return Logger.subscribe(setLogs);
  }, []);

  const hasParts = masterParts.length > 0;

  // Flatten hierarchical list (masters + expanded children) matching MainWindow.RefreshDisplayList
  const displayRows = useMemo(() => {
    const rows: SheetMetalPart[] = [];
    for (const master of masterParts) {
      rows.push(master);
      if (master.isExpanded) {
        for (const child of master.childParts) {
          rows.push(child);
        }
      }
    }
    return rows;
  }, [masterParts]);

  const activePart = useMemo(() => {
    if (!selectedUniqueId) return displayRows[0] ?? null;
    return displayRows.find((r) => r.uniqueId === selectedUniqueId) ?? displayRows[0] ?? null;
  }, [displayRows, selectedUniqueId]);

  const getSelectedParts = (): SheetMetalPart[] => {
    const selected: SheetMetalPart[] = [];
    const addedIds = new Set<string>();

    for (const master of masterParts) {
      if (master.isSelected) {
        if (!addedIds.has(master.uniqueId)) {
          selected.push(master);
          addedIds.add(master.uniqueId);
        }
        for (const child of master.childParts) {
          if (!addedIds.has(child.uniqueId)) {
            selected.push(child);
            addedIds.add(child.uniqueId);
          }
        }
      }
    }
    return selected;
  };

  const handleFindParts = () => {
    Logger.clear();
    Logger.write('=== INICIO Buscar Piezas ===');
    setStatusText('Buscando piezas de chapa en el Proyecto Activo...');
    setProgress(35);

    const detected = SheetMetalDetector.processOccurrences(occurrences);
    setMasterParts(detected);
    if (detected.length > 0) {
      setSelectedUniqueId(detected[0].uniqueId);
    }
    setStatusText(`Encontradas ${detected.length} piezas principales de chapa.`);
    setProgress(null);
  };

  const handleGenerateFlatPatterns = () => {
    const selected = getSelectedParts();
    if (selected.length === 0) {
      setStatusText(
        "Atención: No hay ninguna pieza tildada en la columna 'Sel' para generar desarrollos.",
      );
      return;
    }

    setBusy(true);
    setProgress(50);
    setStatusText('Generando flat patterns...');
    Logger.write('=== Iniciar Generar Flat Patterns ===');

    const selectedSet = new Set(selected.map((p) => p.uniqueId));

    const updatePart = (p: SheetMetalPart): SheetMetalPart => {
      if (!selectedSet.has(p.uniqueId)) return p;
      const length = p.flatPatternLength > 0 ? p.flatPatternLength : 240.0;
      const width = p.flatPatternWidth > 0 ? p.flatPatternWidth : 120.0;
      Logger.write(
        `  GetOrCreateFlatPattern para: ${p.fileName} -> ${length.toFixed(1)}x${width.toFixed(1)} mm`,
      );
      return {
        ...p,
        hasFlatPattern: true,
        flatPatternLength: length,
        flatPatternWidth: width,
        childParts: p.childParts.map(updatePart),
      };
    };

    setMasterParts((prev) => prev.map(updatePart));
    Logger.write('=== Fin Generar Flat Patterns ===');
    setStatusText('Flat patterns generados');
    setProgress(null);
    setBusy(false);
  };

  const handleAutoFlip = () => {
    const selected = getSelectedParts();
    if (selected.length === 0) {
      setStatusText(
        "Atención: No hay ninguna pieza tildada en la columna 'Sel' para alinear.",
      );
      return;
    }

    const selectedSet = new Set(selected.map((p) => p.uniqueId));
    Logger.write('Aplicando AlignLongestEdge a desarrollos seleccionados...');

    const alignPart = (p: SheetMetalPart): SheetMetalPart => {
      if (!selectedSet.has(p.uniqueId)) return p;
      const longest = Math.max(p.flatPatternLength, p.flatPatternWidth);
      const shortest = Math.min(p.flatPatternLength, p.flatPatternWidth);
      return {
        ...p,
        flatPatternLength: longest,
        flatPatternWidth: shortest,
        isAlignedLongestEdge: true,
        childParts: p.childParts.map(alignPart),
      };
    };

    setMasterParts((prev) => prev.map(alignPart));
    setStatusText('Orientación aplicada');
  };

  const handleExportDxf = async () => {
    const selected = getSelectedParts();
    if (selected.length === 0) {
      setStatusText(
        "Atención: No hay ninguna pieza tildada en la columna 'Sel' para exportar.",
      );
      return;
    }

    setBusy(true);
    setProgress(20);
    setStatusText('Exportando a DXF...');
    Logger.clear();
    Logger.write('========== INICIO EXPORTACION ==========');
    Logger.write(`Total piezas seleccionadas: ${selected.length}`);
    Logger.write(`Carpeta destino base: ${settings.outputFolder}`);

    try {
      const zip = new JSZip();
      let exportedCount = 0;

      for (let i = 0; i < selected.length; i++) {
        const part = selected[i];
        // Skip childParts during export loop if parent already triggers _DER/_IZQ?
        // In MainWindow.vb, master has Espejado=true when grouped, or user checks Espejado.
        // If child is a separate mirror occurrence and master already handles _DER/_IZQ, avoid duplicate file:
        if (!part.isMaster && masterParts.some((m) => m.childParts.some((c) => c.uniqueId === part.uniqueId) && m.espejado)) {
          continue;
        }

        Logger.write(`--- Procesando: ${part.fileName} | Estado: ${part.modelStateName} ---`);

        if (part.espejado) {
          const der = DxfExporter.exportPartToDxf(part, settings, false);
          zip.file(der.fullPath, der.content);
          exportedCount += 1;

          const izq = DxfExporter.exportPartToDxf(part, settings, true);
          zip.file(izq.fullPath, izq.content);
          exportedCount += 1;
        } else {
          const std = DxfExporter.exportPartToDxf(part, settings, false);
          zip.file(std.fullPath, std.content);
          exportedCount += 1;
        }

        setProgress(Math.round(((i + 1) / selected.length) * 90));
      }

      Logger.write(`========== FIN EXPORTACION: ${exportedCount} archivos generados ==========`);

      const zipBlob = await zip.generateAsync({ type: 'blob' });
      const url = URL.createObjectURL(zipBlob);
      const a = document.createElement('a');
      a.href = url;
      a.download = `AutoDXF_Export_${new Date().toISOString().slice(0, 10)}.zip`;
      a.click();
      URL.revokeObjectURL(url);

      setStatusText(`Generados ${exportedCount} archivos DXF (descargados en ZIP).`);
    } catch (err) {
      const message = err instanceof Error ? err.message : String(err);
      Logger.write(`ERROR durante la exportación: ${message}`);
      setStatusText('Error en la exportación.');
    } finally {
      setProgress(null);
      setBusy(false);
    }
  };

  const handleExportWord = async () => {
    const selected = getSelectedParts();
    if (selected.length === 0) {
      setStatusText(
        "Atención: No hay ninguna pieza tildada en la columna 'Sel' para el reporte.",
      );
      return;
    }

    setBusy(true);
    setProgress(45);
    setStatusText('Generando reporte Word...');
    Logger.write(`Generando SheetMetalReport.docx para ${selected.length} piezas...`);

    try {
      const blob = await WordReportGenerator.generateReportBlob(selected, settings);
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url;
      a.download = 'SheetMetalReport.docx';
      a.click();
      URL.revokeObjectURL(url);
      Logger.write('Reporte Word generado con éxito: SheetMetalReport.docx');
      setStatusText('Reporte Word generado correctamente.');
    } catch (err) {
      const message = err instanceof Error ? err.message : String(err);
      Logger.write(`ERROR generando reporte Word: ${message}`);
      setStatusText('Error generando reporte Word.');
    } finally {
      setProgress(null);
      setBusy(false);
    }
  };

  const handleSort = (col: SortableColumn) => {
    const nextAsc = sortCol === col ? !sortAsc : true;
    setSortCol(col);
    setSortAsc(nextAsc);

    setMasterParts((prev) =>
      [...prev].sort((a, b) => {
        const va = a[col];
        const vb = b[col];
        let cmp = 0;
        if (typeof va === 'number' && typeof vb === 'number') {
          cmp = va - vb;
        } else {
          cmp = String(va).localeCompare(String(vb));
        }
        return nextAsc ? cmp : -cmp;
      }),
    );
  };

  const toggleExpand = (uniqueId: string) => {
    setMasterParts((prev) =>
      prev.map((m) =>
        m.uniqueId === uniqueId ? { ...m, isExpanded: !m.isExpanded } : m,
      ),
    );
  };

  const togglePartField = (uniqueId: string, field: 'isSelected' | 'espejado') => {
    const patch = (p: SheetMetalPart): SheetMetalPart => {
      if (p.uniqueId === uniqueId) {
        const nextVal = !p[field];
        return {
          ...p,
          [field]: nextVal,
          espejadoDetectadoPor:
            field === 'espejado' && nextVal && !p.espejadoDetectadoPor
              ? 'Manual'
              : p.espejadoDetectadoPor,
        };
      }
      return {
        ...p,
        childParts: p.childParts.map(patch),
      };
    };
    setMasterParts((prev) => prev.map(patch));
  };

  const handleAddCustomOccurrences = (newOccs: RawPartOccurrence[]) => {
    const updated = [...occurrences, ...newOccs];
    setOccurrences(updated);
    const detected = SheetMetalDetector.processOccurrences(updated);
    setMasterParts(detected);
    setStatusText(`Agregadas ${newOccs.length} ocurrencia(s). Total maestras: ${detected.length}`);
  };

  const sortGlyph = (col: SortableColumn) => {
    if (sortCol !== col) return '↕';
    return sortAsc ? '▲' : '▼';
  };

  return (
    <div className="app-shell">
      <div className="title-bar">
        <div className="title-bar-left">
          <Layers size={16} />
          <span>AutoDXF Export Pro</span>
          <span className="title-bar-badge">Sheet Metal Flat Pattern & DXF Engine</span>
        </div>
        <div style={{ fontSize: 12, color: '#d1d5db' }}>
          Proyecto Activo: <strong>Tolva_2026.ipj</strong> → {settings.outputFolder}
        </div>
      </div>

      {/* Top Toolbar */}
      <div className="toolbar">
        <div className="toolbar-group">
          <button
            type="button"
            className="btn btn-primary"
            onClick={handleFindParts}
            disabled={busy}
          >
            <Search size={14} />
            Buscar Piezas
          </button>

          <button
            type="button"
            className="btn"
            onClick={handleGenerateFlatPatterns}
            disabled={!hasParts || busy}
          >
            <FileSpreadsheet size={14} />
            Generar Desarrollos
          </button>

          <button
            type="button"
            className="btn"
            onClick={handleAutoFlip}
            disabled={!hasParts || busy}
          >
            <AlignHorizontalJustifyStart size={14} />
            Alinear Bordes
          </button>

          <button
            type="button"
            className="btn"
            onClick={() => setShowSettings(true)}
          >
            <Settings size={14} />
            Configuración
          </button>
        </div>

        <div className="toolbar-group">
          <button
            type="button"
            className="btn"
            onClick={() => setShowAddPart(true)}
          >
            <Plus size={14} />
            Importar DXF / Agregar Pieza
          </button>
        </div>
      </div>

      {/* Main Grid + Inspector Workspace */}
      <div className="main-workspace">
        <div className="grid-pane">
          {!hasParts ? (
            <div className="empty-state">
              <Search size={34} />
              <div style={{ fontWeight: 600, fontSize: 14, color: '#222' }}>
                Presioná &quot;Buscar Piezas&quot; para escanear el ensamblaje de chapa activo
              </div>
              <div style={{ maxWidth: 480 }}>
                Detecta piezas de chapa metálica, estados de modelo (Model States), piezas
                espejadas (_MIR / MirrorPattern), discrepancias de espesor y prepara la
                exportación masiva de DXF limpios. También podés cargar tus propios archivos
                .DXF con &quot;Importar DXF / Agregar Pieza&quot;.
              </div>
              <button
                type="button"
                className="btn btn-primary"
                onClick={handleFindParts}
              >
                <Search size={14} />
                Buscar Piezas Ahora
              </button>
            </div>
          ) : (
            <div className="grid-scroll">
              <table className="parts-table">
                <thead>
                  <tr>
                    <th style={{ width: 42 }} className="cell-center">
                      Sel
                    </th>
                    <th
                      style={{ width: 210 }}
                      className="sortable"
                      onClick={() => handleSort('stockNumber')}
                    >
                      Nombre Almacenamiento (Stock) {sortGlyph('stockNumber')}
                    </th>
                    <th
                      style={{ width: 120 }}
                      className="sortable"
                      onClick={() => handleSort('modelStateName')}
                    >
                      Estado Modelo {sortGlyph('modelStateName')}
                    </th>
                    <th
                      style={{ width: 115 }}
                      className="sortable"
                      onClick={() => handleSort('partNumber')}
                    >
                      PartNumber {sortGlyph('partNumber')}
                    </th>
                    <th
                      style={{ width: 175 }}
                      className="sortable"
                      onClick={() => handleSort('description')}
                    >
                      Descripción {sortGlyph('description')}
                    </th>
                    <th
                      style={{ width: 115 }}
                      className="sortable"
                      onClick={() => handleSort('material')}
                    >
                      Material {sortGlyph('material')}
                    </th>
                    <th
                      style={{ width: 78 }}
                      className="sortable cell-num"
                      onClick={() => handleSort('thickness')}
                    >
                      Espesor {sortGlyph('thickness')}
                    </th>
                    <th
                      style={{ width: 65 }}
                      className="sortable cell-num"
                      onClick={() => handleSort('quantity')}
                    >
                      Cant. {sortGlyph('quantity')}
                    </th>
                    <th style={{ width: 85 }} className="cell-num">
                      Cant. Derecha
                    </th>
                    <th style={{ width: 90 }} className="cell-num">
                      Cant. Izquierda
                    </th>
                    <th style={{ width: 70 }} className="cell-center">
                      Espejado
                    </th>
                    <th style={{ width: 200 }}>Advertencias</th>
                  </tr>
                </thead>
                <tbody>
                  {displayRows.map((part) => {
                    const rowClasses = [
                      part.isModelState ? 'row-model-state' : '',
                      !part.isMaster ? 'row-child' : '',
                      part.thicknessMismatch ? 'row-mismatch' : '',
                      activePart?.uniqueId === part.uniqueId
                        ? 'row-selected-active'
                        : '',
                    ]
                      .filter(Boolean)
                      .join(' ');

                    return (
                      <tr
                        key={part.uniqueId}
                        className={rowClasses}
                        onClick={() => setSelectedUniqueId(part.uniqueId)}
                      >
                        <td
                          className="cell-center"
                          onClick={(e) => e.stopPropagation()}
                        >
                          <input
                            type="checkbox"
                            checked={part.isSelected}
                            onChange={() =>
                              togglePartField(part.uniqueId, 'isSelected')
                            }
                          />
                        </td>
                        <td title={part.stockNumber}>
                          {part.isMaster ? (
                            part.childParts.length > 0 ? (
                              <button
                                type="button"
                                className="expand-toggle"
                                onClick={(e) => {
                                  e.stopPropagation();
                                  toggleExpand(part.uniqueId);
                                }}
                              >
                                <span style={{ fontFamily: 'monospace' }}>
                                  {part.isExpanded ? '[-]' : '[+]'}
                                </span>
                                <span>{part.stockNumber}</span>
                              </button>
                            ) : (
                              part.stockNumber
                            )
                          ) : (
                            <span>&nbsp;&nbsp;&nbsp;└─ {part.stockNumber}</span>
                          )}
                        </td>
                        <td title={part.modelStateName}>{part.modelStateName}</td>
                        <td title={part.partNumber}>{part.partNumber}</td>
                        <td title={part.description}>{part.description}</td>
                        <td title={part.material}>{part.material}</td>
                        <td className="cell-num">{part.thickness.toFixed(1)}</td>
                        <td className="cell-num">{part.quantity}</td>
                        <td className="cell-num">{part.cantidadDerecha}</td>
                        <td className="cell-num">{part.cantidadIzquierda}</td>
                        <td
                          className="cell-center"
                          onClick={(e) => e.stopPropagation()}
                        >
                          <input
                            type="checkbox"
                            checked={part.espejado}
                            onChange={() =>
                              togglePartField(part.uniqueId, 'espejado')
                            }
                          />
                        </td>
                        <td className="cell-warn" title={part.thicknessMismatchMessage}>
                          {part.thicknessMismatchMessage}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        </div>

        {/* Right Inspector: DXF SVG Preview + Logger */}
        <div className="inspector-pane">
          <div className="tab-bar">
            <button
              type="button"
              className={`tab-btn ${activeTab === 'preview' ? 'active' : ''}`}
              onClick={() => setActiveTab('preview')}
            >
              <Layers size={13} />
              Vista Previa DXF
            </button>
            <button
              type="button"
              className={`tab-btn ${activeTab === 'vb' ? 'active' : ''}`}
              onClick={() => setActiveTab('vb')}
            >
              <Code2 size={13} />
              Clases .vb
            </button>
            <button
              type="button"
              className={`tab-btn ${activeTab === 'log' ? 'active' : ''}`}
              onClick={() => setActiveTab('log')}
            >
              <Terminal size={13} />
              Registro ({logs.length})
            </button>
          </div>

          <div className="inspector-body">
            {activeTab === 'preview' ? (
              <DxfInspectorPanel part={activePart} settings={settings} />
            ) : activeTab === 'vb' ? (
              <VbSourcePanel />
            ) : (
              <div className="log-console">
                {logs.length === 0 ? (
                  <div style={{ color: '#9ca3af' }}>
                    Sin registros todavía. Ejecutá &quot;Buscar Piezas&quot; o &quot;Exportar DXF&quot;.
                  </div>
                ) : (
                  logs.map((entry) => (
                    <div
                      key={entry.id}
                      className={
                        entry.level === 'error'
                          ? 'log-line-error'
                          : entry.level === 'warn'
                            ? 'log-line-warn'
                            : entry.level === 'success'
                              ? 'log-line-success'
                              : ''
                      }
                    >
                      [{entry.timestamp}] {entry.message}
                    </div>
                  ))
                )}
              </div>
            )}
          </div>
        </div>
      </div>

      {/* Bottom Export Bar */}
      <div className="export-bar">
        <div style={{ fontSize: 12, color: '#555' }}>
          {hasParts
            ? `${masterParts.length} maestras | ${getSelectedParts().length} seleccionadas para exportar`
            : 'Ningún ensamblaje escaneado'}
        </div>

        <div className="export-bar-right">
          <button
            type="button"
            className="btn"
            onClick={handleExportWord}
            disabled={!hasParts || busy}
          >
            <FileText size={14} />
            Reporte Word
          </button>

          <button
            type="button"
            className="btn"
            onClick={() => setShowCorteModal(true)}
            disabled={!hasParts || busy || getSelectedParts().length === 0}
          >
            <LayoutGrid size={14} />
            Generar DWG (CORTE)
          </button>

          <button
            type="button"
            className="btn btn-primary"
            onClick={handleExportDxf}
            disabled={!hasParts || busy}
          >
            <FolderOutput size={14} />
            Exportar DXF
          </button>
        </div>
      </div>

      {/* Status Bar */}
      <div className="status-bar">
        {progress !== null && (
          <div className="progress-track">
            <div className="progress-fill" style={{ width: `${progress}%` }} />
          </div>
        )}
        <span>{statusText}</span>
      </div>

      {showSettings && (
        <SettingsModal
          settings={settings}
          onClose={() => setShowSettings(false)}
          onSave={(next) => {
            setSettings(next);
            Logger.write(`Configuración actualizada (DXF=${next.dxfVersion}, Carpeta=${next.outputFolder})`);
          }}
        />
      )}

      {showAddPart && (
        <AddPartModal
          onClose={() => setShowAddPart(false)}
          onAddOccurrences={handleAddCustomOccurrences}
        />
      )}

      {showCorteModal && (
        <CorteMatrixModal
          parts={getSelectedParts()}
          settings={settings}
          onClose={() => setShowCorteModal(false)}
        />
      )}
    </div>
  );
}

export default App;
