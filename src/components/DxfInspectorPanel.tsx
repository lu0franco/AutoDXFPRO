import React, { useMemo, useState } from 'react';
import { Download, Eye } from 'lucide-react';
import { ExportSettings, SheetMetalPart } from '../models/types';
import { DxfExporter } from '../engine/DxfExporter';
import { DxfMirror } from '../engine/DxfMirror';
import { DxfLayerCleaner } from '../engine/DxfLayerCleaner';
import { DxfDocumentPropertiesInjector } from '../engine/DxfDocumentPropertiesInjector';
import { INVENTOR_CLEAN_LAYERS } from '../engine/LayerManager';
import { parseDxfForPreview } from '../engine/DxfParser';

interface DxfInspectorPanelProps {
  part: SheetMetalPart | null;
  settings: ExportSettings;
}

type PreviewMode = 'raw' | 'clean' | 'mirrored';

function arcSvgPath(
  cx: number,
  cy: number,
  r: number,
  startDeg: number,
  endDeg: number,
): string {
  const rad = (d: number) => (d * Math.PI) / 180;
  // Note: SVG Y axis points down, DXF Y axis points up -> invert Y
  const x1 = cx + r * Math.cos(rad(startDeg));
  const y1 = -cy - r * Math.sin(rad(startDeg));
  const x2 = cx + r * Math.cos(rad(endDeg));
  const y2 = -cy - r * Math.sin(rad(endDeg));
  let sweep = endDeg - startDeg;
  if (sweep < 0) sweep += 360;
  const largeArc = sweep > 180 ? 1 : 0;
  return `M ${x1} ${y1} A ${r} ${r} 0 ${largeArc} 0 ${x2} ${y2}`;
}

export const DxfInspectorPanel: React.FC<DxfInspectorPanelProps> = ({ part, settings }) => {
  const [mode, setMode] = useState<PreviewMode>('clean');
  const [showRawCode, setShowRawCode] = useState(false);

  const previewData = useMemo(() => {
    if (!part) return null;

    const rawDxf = DxfExporter.generateRawFlatPatternDxf(part, settings);
    let activeDxf = rawDxf;
    let fileName = DxfExporter.generateFileName(part, settings, part.espejado ? '_DER' : '');

    if (mode === 'clean') {
      if (settings.embedPropertiesInDxf) {
        activeDxf = DxfDocumentPropertiesInjector.injectProperties(activeDxf, part, false);
      }
      const layersToClean = [...INVENTOR_CLEAN_LAYERS];
      if (!settings.includeBendLines) layersToClean.push('BendLines');
      if (!settings.includeBendAnnotations) {
        layersToClean.push('IV_BEND_ANOTATION', 'BendAnnotations');
      }
      activeDxf = DxfLayerCleaner.deepCleanLayers(activeDxf, layersToClean).content;
    } else if (mode === 'mirrored') {
      fileName = DxfExporter.generateFileName(part, settings, '_IZQ');
      activeDxf = DxfMirror.mirrorHorizontal(activeDxf, fileName);
      if (settings.embedPropertiesInDxf) {
        activeDxf = DxfDocumentPropertiesInjector.injectProperties(activeDxf, part, true);
      }
      const layersToClean = [...INVENTOR_CLEAN_LAYERS];
      if (!settings.includeBendLines) layersToClean.push('BendLines');
      if (!settings.includeBendAnnotations) {
        layersToClean.push('IV_BEND_ANOTATION', 'BendAnnotations');
      }
      activeDxf = DxfLayerCleaner.deepCleanLayers(activeDxf, layersToClean).content;
    }

    const parsed = parseDxfForPreview(activeDxf);
    return {
      dxf: activeDxf,
      fileName,
      folderPath: DxfExporter.getOutputFolder(part, settings),
      parsed,
    };
  }, [part, settings, mode]);

  if (!part || !previewData) {
    return (
      <div className="empty-state">
        <Eye size={28} />
        <div>Selecciona una fila de la tabla para previsualizar el desarrollo DXF y sus metadatos.</div>
      </div>
    );
  }

  const { parsed, dxf, fileName, folderPath } = previewData;
  const pad = Math.max(parsed.bounds.width, parsed.bounds.height) * 0.12;
  const vbX = parsed.bounds.minX - pad;
  const vbY = -parsed.bounds.maxY - pad;
  const vbW = parsed.bounds.width + pad * 2;
  const vbH = parsed.bounds.height + pad * 2;
  const strokeW = Math.max(vbW, vbH) * 0.008;

  const handleDownloadSingle = () => {
    const blob = new Blob([dxf], { type: 'application/dxf' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = fileName;
    a.click();
    URL.revokeObjectURL(url);
  };

  return (
    <>
      <div className="preview-controls">
        <button
          type="button"
          className={`preview-chip ${mode === 'raw' ? 'active' : ''}`}
          onClick={() => setMode('raw')}
        >
          Crudo (Inventor)
        </button>
        <button
          type="button"
          className={`preview-chip ${mode === 'clean' ? 'active' : ''}`}
          onClick={() => setMode('clean')}
        >
          Limpio (_DER)
        </button>
        <button
          type="button"
          className={`preview-chip ${mode === 'mirrored' ? 'active' : ''}`}
          onClick={() => setMode('mirrored')}
        >
          Espejado (_IZQ)
        </button>
        <button
          type="button"
          className="preview-chip"
          onClick={handleDownloadSingle}
          title="Descargar este DXF"
        >
          <Download size={12} style={{ verticalAlign: 'middle', marginRight: 3 }} />
          DXF
        </button>
      </div>

      <div className="svg-canvas-box">
        <svg
          width="100%"
          height="100%"
          viewBox={`${vbX} ${vbY} ${vbW} ${vbH}`}
          preserveAspectRatio="xMidYMid meet"
        >
          {parsed.entities.map((ent, idx) => {
            const layerU = ent.layer.toUpperCase();
            const color = layerU.includes('BEND_ANOT')
              ? '#facc15'
              : layerU.includes('BEND')
                ? '#ef4444'
                : layerU.includes('ARC_CENTER')
                  ? '#ec4899'
                  : layerU.includes('INTERIOR')
                    ? '#60a5fa'
                    : '#f8fafc';
            const dash = layerU.includes('BEND') ? `${strokeW * 3} ${strokeW * 2}` : undefined;

            if (ent.type === 'LINE') {
              return (
                <line
                  key={idx}
                  x1={ent.x1}
                  y1={-ent.y1}
                  x2={ent.x2}
                  y2={-ent.y2}
                  stroke={color}
                  strokeWidth={strokeW}
                  strokeDasharray={dash}
                />
              );
            }
            if (ent.type === 'CIRCLE') {
              return (
                <circle
                  key={idx}
                  cx={ent.cx}
                  cy={-ent.cy}
                  r={ent.r}
                  fill="none"
                  stroke={color}
                  strokeWidth={strokeW}
                />
              );
            }
            if (ent.type === 'ARC') {
              return (
                <path
                  key={idx}
                  d={arcSvgPath(ent.cx, ent.cy, ent.r, ent.startAngle, ent.endAngle)}
                  fill="none"
                  stroke={color}
                  strokeWidth={strokeW}
                />
              );
            }
            if (ent.type === 'LWPOLYLINE' && ent.points.length > 0) {
              const d =
                ent.points
                  .map((pt, pIdx) => `${pIdx === 0 ? 'M' : 'L'} ${pt.x} ${-pt.y}`)
                  .join(' ') + (ent.closed ? ' Z' : '');
              return (
                <path
                  key={idx}
                  d={d}
                  fill="none"
                  stroke={color}
                  strokeWidth={strokeW}
                />
              );
            }
            if (ent.type === 'TEXT') {
              return (
                <text
                  key={idx}
                  x={ent.x}
                  y={-ent.y}
                  fill={color}
                  fontSize={Math.max(strokeW * 4, ent.height)}
                  fontFamily="monospace"
                >
                  {ent.text}
                </text>
              );
            }
            return null;
          })}
        </svg>
      </div>

      <div className="meta-card">
        <div className="meta-card-title">
          <span>Destino & Dimensiones</span>
          <span>
            {parsed.bounds.width.toFixed(1)} × {parsed.bounds.height.toFixed(1)} mm
          </span>
        </div>
        <div className="meta-kv-grid">
          <span className="meta-k">Ruta salida:</span>
          <span className="meta-v">
            {folderPath}/{fileName}
          </span>
          <span className="meta-k">Entidades:</span>
          <span className="meta-v">{parsed.entities.length}</span>
          <span className="meta-k">Detectado espejo:</span>
          <span className="meta-v">
            {part.espejado ? `Sí (${part.espejadoDetectadoPor || 'Manual'})` : 'No'}
          </span>
        </div>
      </div>

      <div className="meta-card">
        <div className="meta-card-title">Capas en DXF ({parsed.layers.length})</div>
        <div className="layer-list">
          {parsed.layers.map((layer) => (
            <span key={layer} className="layer-tag">
              {layer}
            </span>
          ))}
        </div>
      </div>

      <div className="meta-card">
        <div className="meta-card-title">
          <span>SUMMARYINFO (Metadatos Inyectados)</span>
        </div>
        {Object.keys(parsed.summaryInfo).length === 0 ? (
          <div style={{ color: '#6b7280', fontSize: 11.5 }}>
            Sin bloque SUMMARYINFO (modo crudo o inyección desactivada).
          </div>
        ) : (
          <div className="meta-kv-grid">
            {Object.entries(parsed.summaryInfo).map(([k, v]) => (
              <React.Fragment key={k}>
                <span className="meta-k">{k}:</span>
                <span className="meta-v">{v}</span>
              </React.Fragment>
            ))}
          </div>
        )}
      </div>

      <div>
        <button
          type="button"
          className="preview-chip"
          onClick={() => setShowRawCode((v) => !v)}
        >
          {showRawCode ? 'Ocultar código DXF' : 'Ver código DXF generado'}
        </button>
        {showRawCode && <pre className="raw-dxf-pre">{dxf.slice(0, 4500)}</pre>}
      </div>
    </>
  );
};
