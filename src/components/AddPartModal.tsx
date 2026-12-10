import React, { useState } from 'react';
import { Upload, X } from 'lucide-react';
import { RawPartOccurrence } from '../engine/SheetMetalDetector';
import { parseDxfForPreview } from '../engine/DxfParser';

interface AddPartModalProps {
  onClose: () => void;
  onAddOccurrences: (occurrences: RawPartOccurrence[]) => void;
}

export const AddPartModal: React.FC<AddPartModalProps> = ({
  onClose,
  onAddOccurrences,
}) => {
  const [partNumber, setPartNumber] = useState('PZA-500');
  const [description, setDescription] = useState('Escuadra de Fijación');
  const [stockNumber, setStockNumber] = useState('CHAPA 3.0mm A36');
  const [material, setMaterial] = useState('Steel Mild');
  const [thickness, setThickness] = useState(3.0);
  const [modelStateName, setModelStateName] = useState('primary');
  const [quantity, setQuantity] = useState(1);
  const [lengthMm, setLengthMm] = useState(260);
  const [widthMm, setWidthMm] = useState(130);
  const [isMirrored, setIsMirrored] = useState(false);
  const [dxfSource, setDxfSource] = useState<string | undefined>(undefined);
  const [uploadedName, setUploadedName] = useState<string>('');

  const handleFileUpload = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) return;
    const text = await file.text();
    const parsed = parseDxfForPreview(text);
    const base = file.name.replace(/\.[^/.]+$/, '');
    setDxfSource(text);
    setUploadedName(file.name);
    setPartNumber(base);
    setStockNumber(base);
    setLengthMm(Number(parsed.bounds.width.toFixed(1)));
    setWidthMm(Number(parsed.bounds.height.toFixed(1)));
    if (file.name.toUpperCase().includes('_MIR') || file.name.toUpperCase().includes('-MIR')) {
      setIsMirrored(true);
    }
  };

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    const fileName = uploadedName || `${partNumber}${isMirrored ? '_MIR' : ''}.ipt`;
    const occ: RawPartOccurrence = {
      fileName,
      fullPath: `C:\\Proyectos\\Importados\\${fileName}`,
      partNumber: isMirrored && !partNumber.toUpperCase().includes('MIR') ? `${partNumber}_MIR` : partNumber,
      description,
      stockNumber,
      material,
      materialPlano: `${material} e=${thickness.toFixed(1)}mm`,
      thickness,
      modelStateName: modelStateName || 'primary',
      isMirrorPattern: isMirrored,
      flatPatternLength: lengthMm,
      flatPatternWidth: widthMm,
      dxfSource,
      featureShape: 'bracket',
    };

    const list: RawPartOccurrence[] = [];
    for (let i = 0; i < Math.max(1, quantity); i++) {
      list.push({ ...occ });
    }
    onAddOccurrences(list);
    onClose();
  };

  return (
    <div className="modal-backdrop">
      <div className="modal-window" style={{ maxWidth: 540 }}>
        <div className="modal-header">
          <span>Importar Archivo DXF / Agregar Pieza de Chapa</span>
          <button
            type="button"
            className="btn"
            style={{ height: 24, padding: '0 6px' }}
            onClick={onClose}
          >
            <X size={14} />
          </button>
        </div>

        <form onSubmit={handleSubmit}>
          <div className="modal-body">
            <div className="meta-card">
              <label
                style={{
                  display: 'flex',
                  alignItems: 'center',
                  gap: 8,
                  cursor: 'pointer',
                  fontWeight: 600,
                }}
              >
                <Upload size={15} />
                <span>
                  {uploadedName
                    ? `DXF cargado: ${uploadedName}`
                    : 'Cargar archivo .DXF real (opcional)'}
                </span>
                <input
                  type="file"
                  accept=".dxf"
                  onChange={handleFileUpload}
                  style={{ display: 'none' }}
                />
              </label>
            </div>

            <div className="form-grid">
              <div className="form-field">
                <label>PartNumber</label>
                <input
                  required
                  value={partNumber}
                  onChange={(e) => setPartNumber(e.target.value)}
                />
              </div>
              <div className="form-field">
                <label>Stock Number</label>
                <input
                  value={stockNumber}
                  onChange={(e) => setStockNumber(e.target.value)}
                />
              </div>
              <div className="form-field" style={{ gridColumn: '1 / -1' }}>
                <label>Descripción</label>
                <input
                  value={description}
                  onChange={(e) => setDescription(e.target.value)}
                />
              </div>
              <div className="form-field">
                <label>Material</label>
                <input
                  value={material}
                  onChange={(e) => setMaterial(e.target.value)}
                />
              </div>
              <div className="form-field">
                <label>Espesor (mm)</label>
                <input
                  type="number"
                  step="0.1"
                  min="0.3"
                  value={thickness}
                  onChange={(e) => setThickness(Number.parseFloat(e.target.value) || 1)}
                />
              </div>
              <div className="form-field">
                <label>Estado Modelo</label>
                <input
                  value={modelStateName}
                  onChange={(e) => setModelStateName(e.target.value)}
                />
              </div>
              <div className="form-field">
                <label>Cantidad</label>
                <input
                  type="number"
                  min="1"
                  value={quantity}
                  onChange={(e) => setQuantity(Number.parseInt(e.target.value, 10) || 1)}
                />
              </div>
              <div className="form-field">
                <label>Largo Desarrollo (mm)</label>
                <input
                  type="number"
                  step="0.1"
                  value={lengthMm}
                  onChange={(e) => setLengthMm(Number.parseFloat(e.target.value) || 100)}
                />
              </div>
              <div className="form-field">
                <label>Ancho Desarrollo (mm)</label>
                <input
                  type="number"
                  step="0.1"
                  value={widthMm}
                  onChange={(e) => setWidthMm(Number.parseFloat(e.target.value) || 80)}
                />
              </div>
            </div>

            <label className="checkbox-row">
              <input
                type="checkbox"
                checked={isMirrored}
                onChange={(e) => setIsMirrored(e.target.checked)}
              />
              Marcar como pieza espejada (_MIR / genera _DER e _IZQ)
            </label>
          </div>

          <div className="modal-footer">
            <button type="button" className="btn" onClick={onClose}>
              Cancelar
            </button>
            <button type="submit" className="btn btn-primary">
              Agregar al Ensamblaje
            </button>
          </div>
        </form>
      </div>
    </div>
  );
};
