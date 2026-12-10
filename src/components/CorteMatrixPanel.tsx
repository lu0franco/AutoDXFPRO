import { useMemo, useState } from 'react';
import { Download, X } from 'lucide-react';
import { ExportSettings, SheetMetalPart } from '../models/types';
import { buildCorteMatrixLayout, exportCorteMatrixToDxf } from '../engine/DwgCorteLayout';

interface CorteMatrixModalProps {
  parts: SheetMetalPart[];
  settings: ExportSettings;
  onClose: () => void;
}

export function CorteMatrixModal({ parts, settings, onClose }: CorteMatrixModalProps) {
  const [projectCode, setProjectCode] = useState('OT-26323');
  const [assemblyQty, setAssemblyQty] = useState(1);

  const layout = useMemo(
    () => buildCorteMatrixLayout(parts, settings, projectCode, assemblyQty),
    [parts, settings, projectCode, assemblyQty],
  );

  const handleDownloadCorteDxf = () => {
    const content = exportCorteMatrixToDxf(layout);
    const blob = new Blob([content], { type: 'application/dxf' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `${projectCode}_CORTE_1a1.dxf`;
    a.click();
    URL.revokeObjectURL(url);
  };

  const pad = 120;
  const vbW = layout.totalWidthMm + pad * 2;
  const vbH = layout.totalHeightMm + pad * 2;

  return (
    <div className="modal-backdrop">
      <div
        className="modal-window"
        style={{ maxWidth: 1180, width: '95vw', height: '90vh' }}
      >
        <div className="modal-header">
          <span>
            Vista Previa Plano CORTE (1:1 por Espesor y Material) — Estilo iLogic
          </span>
          <button
            type="button"
            className="btn"
            style={{ height: 24, padding: '0 6px' }}
            onClick={onClose}
          >
            <X size={14} />
          </button>
        </div>

        <div
          style={{
            display: 'flex',
            gap: 12,
            padding: '8px 14px',
            background: '#f8fafc',
            borderBottom: '1px solid #cbd5e1',
            alignItems: 'center',
            flexWrap: 'wrap',
          }}
        >
          <label style={{ display: 'flex', alignItems: 'center', gap: 6, fontSize: 12 }}>
            <strong>OT / Proyecto:</strong>
            <input
              value={projectCode}
              onChange={(e) => setProjectCode(e.target.value)}
              style={{
                height: 26,
                width: 120,
                padding: '0 6px',
                border: '1px solid #94a3b8',
              }}
            />
          </label>
          <label style={{ display: 'flex', alignItems: 'center', gap: 6, fontSize: 12 }}>
            <strong>CANT Conjunto:</strong>
            <input
              type="number"
              min={1}
              value={assemblyQty}
              onChange={(e) => setAssemblyQty(Number.parseInt(e.target.value, 10) || 1)}
              style={{
                height: 26,
                width: 65,
                padding: '0 6px',
                border: '1px solid #94a3b8',
              }}
            />
          </label>
          <div style={{ fontSize: 12, color: '#475569' }}>
            Hoja <strong>CORTE</strong>: {Math.round(layout.totalWidthMm)} ×{' '}
            {Math.round(layout.totalHeightMm)} mm | {layout.thicknesses.length} espesores ×{' '}
            {layout.materials.length} materiales
          </div>
          <div style={{ marginLeft: 'auto', display: 'flex', gap: 8 }}>
            <button
              type="button"
              className="btn btn-primary"
              onClick={handleDownloadCorteDxf}
            >
              <Download size={14} />
              Descargar Tabla CORTE 1:1 (.dxf)
            </button>
          </div>
        </div>

        <div style={{ flex: 1, overflow: 'auto', background: '#e2e8f0', padding: 12 }}>
          <div
            style={{
              background: '#ffffff',
              border: '1px solid #94a3b8',
              width: '100%',
              height: '100%',
              minHeight: 500,
            }}
          >
            <svg
              width="100%"
              height="100%"
              viewBox={`${-pad} ${-pad} ${vbW} ${vbH}`}
              preserveAspectRatio="xMidYMid meet"
            >
              {/* Outer border & grid */}
              <rect
                x={0}
                y={0}
                width={layout.totalWidthMm}
                height={layout.totalHeightMm}
                fill="#ffffff"
                stroke="#0f172a"
                strokeWidth={8}
              />

              {/* Top-left corner cell */}
              <rect
                x={0}
                y={0}
                width={layout.leftColWidthMm}
                height={layout.topRowHeightMm}
                fill="#f8fafc"
                stroke="#0f172a"
                strokeWidth={6}
              />
              <text
                x={layout.leftColWidthMm / 2}
                y={layout.topRowHeightMm * 0.42}
                textAnchor="middle"
                fontSize={44}
                fontWeight="bold"
                fill="#0f172a"
              >
                {layout.projectCode}
              </text>
              <text
                x={layout.leftColWidthMm / 2}
                y={layout.topRowHeightMm * 0.68}
                textAnchor="middle"
                fontSize={42}
                fill="#0f172a"
              >
                CANT: {layout.assemblyQty}
              </text>

              {/* Material column headers */}
              {(() => {
                let x = layout.leftColWidthMm;
                return layout.materials.map((mat) => {
                  const w = layout.colWidthsMm[mat];
                  const el = (
                    <g key={`mat-${mat}`}>
                      <rect
                        x={x}
                        y={0}
                        width={w}
                        height={layout.topRowHeightMm}
                        fill="#f8fafc"
                        stroke="#0f172a"
                        strokeWidth={6}
                      />
                      <text
                        x={x + w / 2}
                        y={layout.topRowHeightMm / 2 + 16}
                        textAnchor="middle"
                        fontSize={48}
                        fontWeight="bold"
                        fill="#0f172a"
                      >
                        MATERIAL: {mat}
                      </text>
                    </g>
                  );
                  x += w;
                  return el;
                });
              })()}

              {/* Thickness row headers */}
              {(() => {
                let y = layout.topRowHeightMm;
                return layout.thicknesses.map((thk) => {
                  const el = (
                    <g key={`thk-${thk.label}`}>
                      <rect
                        x={0}
                        y={y}
                        width={layout.leftColWidthMm}
                        height={thk.heightMm}
                        fill="#f8fafc"
                        stroke="#0f172a"
                        strokeWidth={6}
                      />
                      <text
                        x={layout.leftColWidthMm / 2}
                        y={y + thk.heightMm / 2 + 16}
                        textAnchor="middle"
                        fontSize={48}
                        fontWeight="bold"
                        fill="#0f172a"
                      >
                        {thk.label}
                      </text>
                    </g>
                  );
                  y += thk.heightMm;
                  return el;
                });
              })()}

              {/* Matrix Cells + 1:1 Flat Pattern Views */}
              {layout.cells.map((cell) => {
                // Convert Inventor Y (bottom-up) to SVG Y (top-down)
                const svgCellY = layout.totalHeightMm - cell.yTopMm;
                return (
                  <g key={`cell-${cell.thicknessLabel}-${cell.material}`}>
                    <rect
                      x={cell.xMm}
                      y={svgCellY}
                      width={cell.widthMm}
                      height={cell.heightMm}
                      fill="#ffffff"
                      stroke="#0f172a"
                      strokeWidth={5}
                    />
                    {cell.items.map((item, idx) => {
                      const b = item.parsed.bounds;
                      const geoCx = (b.minX + b.maxX) / 2;
                      const geoCy = (b.minY + b.maxY) / 2;
                      const svgCenterY = layout.totalHeightMm - item.centerYMm;
                      const dx = item.centerXMm - geoCx;
                      const dyInv = item.centerYMm - geoCy;

                      const labelTopY = svgCenterY - item.heightMm / 2 - 260;

                      return (
                        <g key={`${item.part.uniqueId}-${item.labelSuffix}-${idx}`}>
                          {/* iLogic CorteStyle Label */}
                          <text
                            x={item.centerXMm}
                            y={labelTopY}
                            textAnchor="middle"
                            fontSize={38}
                            fill="#0f172a"
                          >
                            <tspan x={item.centerXMm} dy={0} fontWeight="bold">
                              {item.part.partNumber}
                              {item.labelSuffix}
                            </tspan>
                            <tspan x={item.centerXMm} dy={46}>
                              {item.part.description || '-'}
                            </tspan>
                            <tspan x={item.centerXMm} dy={46}>
                              1 : 1
                            </tspan>
                            <tspan x={item.centerXMm} dy={46}>
                              {item.materialPlano}
                            </tspan>
                            <tspan x={item.centerXMm} dy={46} fontWeight="bold">
                              CANT: {item.cantidadUsada}
                            </tspan>
                          </text>

                          {/* Part 1:1 Geometry */}
                          {item.parsed.entities.map((ent, eIdx) => {
                            if (ent.type === 'LINE') {
                              return (
                                <line
                                  key={eIdx}
                                  x1={ent.x1 + dx}
                                  y1={layout.totalHeightMm - (ent.y1 + dyInv)}
                                  x2={ent.x2 + dx}
                                  y2={layout.totalHeightMm - (ent.y2 + dyInv)}
                                  stroke="#0f172a"
                                  strokeWidth={4}
                                />
                              );
                            }
                            if (ent.type === 'CIRCLE') {
                              return (
                                <circle
                                  key={eIdx}
                                  cx={ent.cx + dx}
                                  cy={layout.totalHeightMm - (ent.cy + dyInv)}
                                  r={ent.r}
                                  fill="none"
                                  stroke="#0f172a"
                                  strokeWidth={4}
                                />
                              );
                            }
                            if (ent.type === 'LWPOLYLINE' && ent.points.length > 0) {
                              const d =
                                ent.points
                                  .map(
                                    (pt, pIdx) =>
                                      `${pIdx === 0 ? 'M' : 'L'} ${pt.x + dx} ${
                                        layout.totalHeightMm - (pt.y + dyInv)
                                      }`,
                                  )
                                  .join(' ') + (ent.closed ? ' Z' : '');
                              return (
                                <path
                                  key={eIdx}
                                  d={d}
                                  fill="none"
                                  stroke="#0f172a"
                                  strokeWidth={4}
                                />
                              );
                            }
                            return null;
                          })}

                          {/* COTAS DE CORTE overall width/height callouts */}
                          <text
                            x={item.centerXMm}
                            y={svgCenterY + item.heightMm / 2 + 46}
                            textAnchor="middle"
                            fontSize={34}
                            fill="#0369a1"
                          >
                            {Math.round(item.widthMm)} × {Math.round(item.heightMm)}
                          </text>
                        </g>
                      );
                    })}
                  </g>
                );
              })}
            </svg>
          </div>
        </div>

        <div className="modal-footer">
          <span style={{ marginRight: 'auto', fontSize: 12, color: '#475569' }}>
            En Autodesk Inventor, usá el botón <strong>Generar DWG (CORTE)</strong> del
            Add-in (<code>DwgCorteGenerator.vb</code>) para crear el <code>.dwg</code>{' '}
            nativo con vistas vivas y tags iLogic.
          </span>
          <button type="button" className="btn" onClick={onClose}>
            Cerrar
          </button>
        </div>
      </div>
    </div>
  );
}
