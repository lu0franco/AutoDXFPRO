import React, { useState } from 'react';
import { X } from 'lucide-react';
import { ExportSettings } from '../models/types';
import { DEFAULT_LAYERS } from '../engine/LayerManager';

interface SettingsModalProps {
  settings: ExportSettings;
  onClose: () => void;
  onSave: (next: ExportSettings) => void;
}

const TOKENS = [
  '{PartNumber}',
  '{Thickness}',
  '{Material}',
  '{ModelState}',
  '{FileName}',
  '{Description}',
];

export const SettingsModal: React.FC<SettingsModalProps> = ({
  settings,
  onClose,
  onSave,
}) => {
  const [draft, setDraft] = useState<ExportSettings>({ ...settings });

  const appendToken = (token: string) => {
    setDraft((prev) => ({
      ...prev,
      fileNamingTemplate: prev.fileNamingTemplate
        ? `${prev.fileNamingTemplate}_${token}`
        : token,
    }));
  };

  return (
    <div className="modal-backdrop">
      <div className="modal-window">
        <div className="modal-header">
          <span>Configuración de Exportación (ExportSettings)</span>
          <button
            type="button"
            className="btn"
            style={{ height: 24, padding: '0 6px' }}
            onClick={onClose}
          >
            <X size={14} />
          </button>
        </div>

        <div className="modal-body">
          <div className="form-grid">
            <div className="form-field">
              <label>Versión DXF (AcadVersion)</label>
              <select
                value={draft.dxfVersion}
                onChange={(e) =>
                  setDraft({
                    ...draft,
                    dxfVersion: e.target.value as ExportSettings['dxfVersion'],
                  })
                }
              >
                <option value="R12">AutoCAD R12 (AC1009)</option>
                <option value="2000">AutoCAD 2000 (AC1015)</option>
                <option value="2010">AutoCAD 2010 (AC1024)</option>
                <option value="2018">AutoCAD 2018 (AC1032)</option>
              </select>
            </div>

            <div className="form-field">
              <label>Tolerancia Spline → Arco (mm)</label>
              <input
                type="number"
                step="0.005"
                min="0.001"
                value={draft.tolerance}
                onChange={(e) =>
                  setDraft({
                    ...draft,
                    tolerance: Number.parseFloat(e.target.value) || 0.01,
                  })
                }
              />
            </div>

            <div className="form-field" style={{ gridColumn: '1 / -1' }}>
              <label>Carpeta Base de Salida</label>
              <input
                type="text"
                value={draft.outputFolder}
                onChange={(e) => setDraft({ ...draft, outputFolder: e.target.value })}
              />
            </div>

            <div className="form-field" style={{ gridColumn: '1 / -1' }}>
              <label>Plantilla de Nombre de Archivo</label>
              <input
                type="text"
                value={draft.fileNamingTemplate}
                onChange={(e) =>
                  setDraft({ ...draft, fileNamingTemplate: e.target.value })
                }
              />
              <div style={{ display: 'flex', gap: 4, flexWrap: 'wrap', marginTop: 4 }}>
                {TOKENS.map((t) => (
                  <button
                    key={t}
                    type="button"
                    className="preview-chip"
                    onClick={() => appendToken(t)}
                  >
                    + {t}
                  </button>
                ))}
              </div>
            </div>
          </div>

          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 8 }}>
            <label className="checkbox-row">
              <input
                type="checkbox"
                checked={draft.createSubfoldersByThickness}
                onChange={(e) =>
                  setDraft({ ...draft, createSubfoldersByThickness: e.target.checked })
                }
              />
              Subcarpetas por espesor (t=Xmm)
            </label>
            <label className="checkbox-row">
              <input
                type="checkbox"
                checked={draft.createSubfoldersByMaterial}
                onChange={(e) =>
                  setDraft({ ...draft, createSubfoldersByMaterial: e.target.checked })
                }
              />
              Subcarpetas por material
            </label>
            <label className="checkbox-row">
              <input
                type="checkbox"
                checked={draft.embedPropertiesInDxf}
                onChange={(e) =>
                  setDraft({ ...draft, embedPropertiesInDxf: e.target.checked })
                }
              />
              Inyectar SUMMARYINFO en DXF
            </label>
            <label className="checkbox-row">
              <input
                type="checkbox"
                checked={draft.splineToArc}
                onChange={(e) => setDraft({ ...draft, splineToArc: e.target.checked })}
              />
              Simplificar Splines a Arcos
            </label>
            <label className="checkbox-row">
              <input
                type="checkbox"
                checked={draft.includeBendLines}
                onChange={(e) =>
                  setDraft({ ...draft, includeBendLines: e.target.checked })
                }
              />
              Conservar capa BendLines
            </label>
            <label className="checkbox-row">
              <input
                type="checkbox"
                checked={draft.includeBendAnnotations}
                onChange={(e) =>
                  setDraft({ ...draft, includeBendAnnotations: e.target.checked })
                }
              />
              Incluir anotaciones de plegado
            </label>
          </div>

          <div className="meta-card">
            <div className="meta-card-title">Mapeo de Capas Estándar (LayerManager)</div>
            <table className="parts-table" style={{ fontSize: 11.5 }}>
              <thead>
                <tr>
                  <th>Capa</th>
                  <th>Tipo</th>
                  <th>Color</th>
                  <th>Línea</th>
                  <th>Grosor</th>
                </tr>
              </thead>
              <tbody>
                {DEFAULT_LAYERS.map((l) => (
                  <tr key={l.layerName} style={{ height: 22 }}>
                    <td>{l.layerName}</td>
                    <td>{l.type}</td>
                    <td>
                      <span
                        style={{
                          display: 'inline-block',
                          width: 10,
                          height: 10,
                          background: l.color,
                          border: '1px solid #999',
                          marginRight: 6,
                        }}
                      />
                      {l.color}
                    </td>
                    <td>{l.lineType}</td>
                    <td>{l.lineWeight} mm</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>

        <div className="modal-footer">
          <button type="button" className="btn" onClick={onClose}>
            Cancelar
          </button>
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => {
              onSave(draft);
              onClose();
            }}
          >
            Guardar Configuración
          </button>
        </div>
      </div>
    </div>
  );
};
