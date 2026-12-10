import { useState } from 'react';
import JSZip from 'jszip';
import { Check, Copy, Download, FileCode2, FolderArchive } from 'lucide-react';

import vbprojRaw from '../../AutoDXF/AutoDXF.vbproj?raw';
import addinRaw from '../../AutoDXF/AutoDXF.addin?raw';
import autoDxfAddInVb from '../../AutoDXF/AutoDXFAddIn.vb?raw';
import mainWindowVb from '../../AutoDXF/MainWindow.vb?raw';
import inventorServiceVb from '../../AutoDXF/InventorService.vb?raw';
import sheetMetalDetectorVb from '../../AutoDXF/SheetMetalDetector.vb?raw';
import sheetMetalPartVb from '../../AutoDXF/SheetMetalPart.vb?raw';
import flatPatternGeneratorVb from '../../AutoDXF/FlatPatternGenerator.vb?raw';
import dwgCorteGeneratorVb from '../../AutoDXF/DwgCorteGenerator.vb?raw';
import dxfExporterVb from '../../AutoDXF/DxfExporter.vb?raw';
import dxfMirrorVb from '../../AutoDXF/DxfMirror.vb?raw';
import dxfLayerCleanerVb from '../../AutoDXF/DxfLayerCleaner.vb?raw';
import dxfDocPropsVb from '../../AutoDXF/DxfDocumentPropertiesInjector.vb?raw';
import exportSettingsVb from '../../AutoDXF/ExportSettings.vb?raw';
import layerConfigVb from '../../AutoDXF/LayerConfiguration.vb?raw';
import layerManagerVb from '../../AutoDXF/LayerManager.vb?raw';
import wordReportVb from '../../AutoDXF/WordReportGenerator.vb?raw';
import loggerVb from '../../AutoDXF/Logger.vb?raw';

interface VbSourceFile {
  name: string;
  content: string;
}

const VB_FILES: VbSourceFile[] = [
  { name: 'DwgCorteGenerator.vb', content: dwgCorteGeneratorVb },
  { name: 'AutoDXFAddIn.vb', content: autoDxfAddInVb },
  { name: 'MainWindow.vb', content: mainWindowVb },
  { name: 'InventorService.vb', content: inventorServiceVb },
  { name: 'SheetMetalDetector.vb', content: sheetMetalDetectorVb },
  { name: 'SheetMetalPart.vb', content: sheetMetalPartVb },
  { name: 'FlatPatternGenerator.vb', content: flatPatternGeneratorVb },
  { name: 'DxfExporter.vb', content: dxfExporterVb },
  { name: 'DxfMirror.vb', content: dxfMirrorVb },
  { name: 'DxfLayerCleaner.vb', content: dxfLayerCleanerVb },
  { name: 'DxfDocumentPropertiesInjector.vb', content: dxfDocPropsVb },
  { name: 'ExportSettings.vb', content: exportSettingsVb },
  { name: 'LayerConfiguration.vb', content: layerConfigVb },
  { name: 'LayerManager.vb', content: layerManagerVb },
  { name: 'WordReportGenerator.vb', content: wordReportVb },
  { name: 'Logger.vb', content: loggerVb },
  { name: 'AutoDXF.vbproj', content: vbprojRaw },
  { name: 'AutoDXF.addin', content: addinRaw },
];

export function VbSourcePanel() {
  const [selectedName, setSelectedName] = useState<string>('AutoDXFAddIn.vb');
  const [copied, setCopied] = useState(false);

  const activeFile =
    VB_FILES.find((f) => f.name === selectedName) ?? VB_FILES[0];

  const handleCopy = async () => {
    await navigator.clipboard.writeText(activeFile.content);
    setCopied(true);
    setTimeout(() => setCopied(false), 1500);
  };

  const handleDownloadSingle = () => {
    const blob = new Blob([activeFile.content], { type: 'text/plain;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = activeFile.name;
    a.click();
    URL.revokeObjectURL(url);
  };

  const handleDownloadZip = async () => {
    const zip = new JSZip();
    const folder = zip.folder('AutoDXF');
    if (folder) {
      for (const file of VB_FILES) {
        folder.file(file.name, file.content);
      }
    }
    const blob = await zip.generateAsync({ type: 'blob' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = 'AutoDXF_InventorAddIn_VB.zip';
    a.click();
    URL.revokeObjectURL(url);
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 8, height: '100%' }}>
      <div style={{ display: 'flex', gap: 6, alignItems: 'center', flexWrap: 'wrap' }}>
        <select
          value={selectedName}
          onChange={(e) => setSelectedName(e.target.value)}
          style={{
            flex: 1,
            minWidth: 160,
            height: 28,
            padding: '2px 6px',
            border: '1px solid #a0a0a0',
            borderRadius: 3,
            background: '#fff',
            font: 'inherit',
          }}
        >
          {VB_FILES.map((file) => (
            <option key={file.name} value={file.name}>
              {file.name}
            </option>
          ))}
        </select>

        <button type="button" className="preview-chip" onClick={handleCopy} title="Copiar clase .vb">
          {copied ? <Check size={12} /> : <Copy size={12} />}
        </button>

        <button
          type="button"
          className="preview-chip"
          onClick={handleDownloadSingle}
          title="Descargar archivo .vb"
        >
          <Download size={12} />
        </button>

        <button
          type="button"
          className="preview-chip active"
          onClick={handleDownloadZip}
          title="Descargar proyecto completo VB.NET (.zip)"
        >
          <FolderArchive size={12} style={{ verticalAlign: 'middle', marginRight: 4 }} />
          ZIP .vb
        </button>
      </div>

      <div
        style={{
          fontSize: 11.5,
          color: '#4b5563',
          display: 'flex',
          alignItems: 'center',
          gap: 6,
        }}
      >
        <FileCode2 size={13} />
        <span>
          <strong>/AutoDXF/{activeFile.name}</strong> ({activeFile.content.split('\n').length} líneas)
        </span>
      </div>

      <pre
        className="raw-dxf-pre"
        style={{
          flex: 1,
          maxHeight: 'none',
          margin: 0,
          whiteSpace: 'pre',
          overflow: 'auto',
          lineHeight: 1.4,
        }}
      >
        {activeFile.content}
      </pre>
    </div>
  );
}
