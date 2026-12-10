import { ExportedDxfFile, ExportSettings, SheetMetalPart } from '../models/types';
import { DxfDocumentPropertiesInjector } from './DxfDocumentPropertiesInjector';
import { DxfLayerCleaner } from './DxfLayerCleaner';
import { DxfMirror } from './DxfMirror';
import { INVENTOR_CLEAN_LAYERS } from './LayerManager';
import { Logger } from './Logger';

const ACAD_VERSION_CODES: Record<ExportSettings['dxfVersion'], string> = {
  R12: 'AC1009',
  '2000': 'AC1015',
  '2010': 'AC1024',
  '2018': 'AC1032',
};

export class DxfExporter {
  public static defaultSettings(): ExportSettings {
    return {
      includeBendLines: true,
      includeBendAnnotations: true,
      splineToArc: true,
      tolerance: 0.01,
      dxfVersion: '2000',
      layerMapping: 'Default',
      embedPropertiesInDxf: true,
      outputFolder: '03 - CORTES',
      createSubfoldersByThickness: true,
      createSubfoldersByMaterial: false,
      fileNamingTemplate: '{PartNumber}_{Thickness}mm_{ModelState}',
    };
  }

  public static generateFileName(
    part: SheetMetalPart,
    settings: ExportSettings,
    suffix = '',
  ): string {
    const baseName = part.fileName.replace(/\.[^/.]+$/, '');
    let result = settings.fileNamingTemplate
      .replace(/\{PartNumber\}/g, part.partNumber || 'NO_PN')
      .replace(/\{Thickness\}/g, part.thickness.toFixed(1))
      .replace(/\{Material\}/g, part.material || 'NO_MAT')
      .replace(/\{Description\}/g, part.description || 'NO_DESC')
      .replace(/\{FileName\}/g, baseName || 'PART')
      .replace(/\{ModelState\}/g, part.modelStateName || 'primary');

    let stateSuffix = '';
    if (part.isModelState && part.modelStateName && part.modelStateName !== 'primary') {
      stateSuffix = `_${part.modelStateName}`;
    }

    // Sanitize filename characters matching Path.GetInvalidFileNameChars
    result = result.replace(/[<>:"/\\|?*]/g, '_');
    const safeStateSuffix = stateSuffix.replace(/[<>:"/\\|?*]/g, '_');

    return `${result}${safeStateSuffix}${suffix}.dxf`;
  }

  public static getOutputFolder(part: SheetMetalPart, settings: ExportSettings): string {
    const segments: string[] = [];
    const base = (settings.outputFolder || '03 - CORTES').replace(/[\\/]+$/g, '');
    if (base) segments.push(base);

    if (settings.createSubfoldersByThickness) {
      segments.push(`t=${part.thickness.toFixed(1)}mm`);
    }

    if (settings.createSubfoldersByMaterial) {
      const safeMat = (part.material || 'Generic').replace(/[<>:"/\\|?*]/g, '_');
      segments.push(safeMat);
    }

    return segments.join('/');
  }

  /**
   * Generates a valid ASCII DXF flat pattern for a part (or uses part.dxfSource if user uploaded one).
   * Includes outer contour, cutout/holes, and Inventor-style IV_BEND / IV_BEND_DOWN / IV_ARC_CENTERS layers
   * so that layer cleaning, mirroring, and metadata injection can be inspected and exported end-to-end.
   */
  public static generateRawFlatPatternDxf(
    part: SheetMetalPart,
    settings: ExportSettings,
  ): string {
    if (part.dxfSource && part.dxfSource.trim().length > 0) {
      return part.dxfSource;
    }

    const rawL = part.flatPatternLength > 0 ? part.flatPatternLength : part.largoPlano || 240;
    const rawW = part.flatPatternWidth > 0 ? part.flatPatternWidth : part.anchoPlano || 120;

    // Orient longest edge horizontally when AutoFlip / AlignLongestEdge is applied
    const L = part.isAlignedLongestEdge ? Math.max(rawL, rawW) : rawL;
    const W = part.isAlignedLongestEdge ? Math.min(rawL, rawW) : rawW;

    const acadVer = ACAD_VERSION_CODES[settings.dxfVersion] || 'AC1015';
    const lines: string[] = [];

    const pushPair = (code: number, value: string | number) => {
      lines.push(String(code), String(value));
    };

    // HEADER
    pushPair(0, 'SECTION');
    pushPair(2, 'HEADER');
    pushPair(9, '$ACADVER');
    pushPair(1, acadVer);
    pushPair(9, '$INSUNITS');
    pushPair(70, 4); // mm
    pushPair(0, 'ENDSEC');

    // TABLES (LAYER definitions including Inventor helper layers)
    pushPair(0, 'SECTION');
    pushPair(2, 'TABLES');
    pushPair(0, 'TABLE');
    pushPair(2, 'LAYER');
    pushPair(70, 6);

    const layers: Array<{ name: string; color: number }> = [
      { name: 'IV_OUTER_PROFILE', color: 7 },
      { name: 'IV_INTERIOR_PROFILES', color: 5 },
      { name: 'IV_BEND', color: 1 },
      { name: 'IV_BEND_DOWN', color: 3 },
      { name: 'IV_BEND_ANOTATION', color: 2 },
      { name: 'IV_ARC_CENTERS', color: 6 },
    ];

    for (const l of layers) {
      pushPair(0, 'LAYER');
      pushPair(2, l.name);
      pushPair(70, 0);
      pushPair(62, l.color);
      pushPair(6, 'CONTINUOUS');
    }

    pushPair(0, 'ENDTAB');
    pushPair(0, 'ENDSEC');

    // ENTITIES
    pushPair(0, 'SECTION');
    pushPair(2, 'ENTITIES');

    const shape = part.featureShape ?? 'bracket';
    const holeR = Math.max(3, Math.min(L, W) * 0.045);
    const margin = Math.max(12, Math.min(L, W) * 0.14);

    if (shape === 'gusset') {
      // Chamfered triangular/trapezoidal gusset contour
      const c = Math.min(L, W) * 0.25;
      const pts: Array<[number, number]> = [
        [0, 0],
        [L, 0],
        [L, W * 0.35],
        [L - c, W],
        [0, W],
      ];
      this.appendPolyline(lines, 'IV_OUTER_PROFILE', pts, true);
      this.appendCircle(lines, 'IV_INTERIOR_PROFILES', margin, margin, holeR);
      this.appendCircle(lines, 'IV_INTERIOR_PROFILES', L - margin, margin, holeR);
    } else if (shape === 'cover') {
      // Notched corner cover plate + center cutout
      const notch = Math.min(L, W) * 0.16;
      const pts: Array<[number, number]> = [
        [notch, 0],
        [L - notch, 0],
        [L - notch, notch],
        [L, notch],
        [L, W - notch],
        [L - notch, W - notch],
        [L - notch, W],
        [notch, W],
        [notch, W - notch],
        [0, W - notch],
        [0, notch],
        [notch, notch],
      ];
      this.appendPolyline(lines, 'IV_OUTER_PROFILE', pts, true);
      // Center rectangular window
      const cw = L * 0.32;
      const ch = W * 0.32;
      const cx = (L - cw) / 2;
      const cy = (W - ch) / 2;
      this.appendPolyline(
        lines,
        'IV_INTERIOR_PROFILES',
        [
          [cx, cy],
          [cx + cw, cy],
          [cx + cw, cy + ch],
          [cx, cy + ch],
        ],
        true,
      );
      this.appendCircle(lines, 'IV_INTERIOR_PROFILES', notch * 1.4, W / 2, holeR);
      this.appendCircle(lines, 'IV_INTERIOR_PROFILES', L - notch * 1.4, W / 2, holeR);
    } else if (shape === 'channel') {
      // U-channel flat pattern with two bend lines
      this.appendPolyline(
        lines,
        'IV_OUTER_PROFILE',
        [
          [0, 0],
          [L, 0],
          [L, W],
          [0, W],
        ],
        true,
      );
      this.appendLine(lines, 'IV_BEND', 0, W * 0.28, L, W * 0.28);
      this.appendLine(lines, 'IV_BEND_DOWN', 0, W * 0.72, L, W * 0.72);
      this.appendCircle(lines, 'IV_INTERIOR_PROFILES', margin, W / 2, holeR);
      this.appendCircle(lines, 'IV_INTERIOR_PROFILES', L - margin, W / 2, holeR);
      this.appendCircle(lines, 'IV_INTERIOR_PROFILES', L / 2, W / 2, holeR * 1.3);
    } else {
      // Asymmetric L-notch bracket / plate (makes horizontal mirror visually obvious!)
      const stepX = L * 0.22;
      const stepY = W * 0.3;
      const pts: Array<[number, number]> = [
        [0, 0],
        [L, 0],
        [L, W - stepY],
        [L - stepX, W],
        [0, W],
      ];
      this.appendPolyline(lines, 'IV_OUTER_PROFILE', pts, true);
      // Mounting holes (asymmetric)
      this.appendCircle(lines, 'IV_INTERIOR_PROFILES', margin, margin, holeR);
      this.appendCircle(lines, 'IV_INTERIOR_PROFILES', margin, W - margin, holeR);
      this.appendCircle(lines, 'IV_INTERIOR_PROFILES', L - margin * 1.1, margin, holeR * 1.2);
      // Bend line
      this.appendLine(lines, 'IV_BEND', L * 0.34, 0, L * 0.34, W);
    }

    // Arc center marker (Inventor always emits these, cleaned by DxfLayerCleaner)
    this.appendLine(lines, 'IV_ARC_CENTERS', margin - 2, margin, margin + 2, margin);
    this.appendLine(lines, 'IV_ARC_CENTERS', margin, margin - 2, margin, margin + 2);

    if (settings.includeBendAnnotations) {
      pushPair(0, 'TEXT');
      pushPair(8, 'IV_BEND_ANOTATION');
      pushPair(10, (L * 0.36).toFixed(3));
      pushPair(20, (W * 0.5).toFixed(3));
      pushPair(40, Math.max(3, Math.min(8, W * 0.05)).toFixed(2));
      pushPair(1, 'UP 90.0 DEG R1.5');
    }

    pushPair(0, 'ENDSEC');
    pushPair(0, 'EOF');

    return lines.join('\n') + '\n';
  }

  public static exportPartToDxf(
    part: SheetMetalPart,
    settings: ExportSettings,
    mirror = false,
  ): ExportedDxfFile {
    Logger.write(`=== INICIO ExportToDxf: ${part.fileName} (mirror=${mirror}) ===`);
    const folderPath = this.getOutputFolder(part, settings);
    const suffix = part.espejado ? (mirror ? '_IZQ' : '_DER') : '';
    const fileName = this.generateFileName(part, settings, suffix);
    const fullPath = `${folderPath}/${fileName}`;
    Logger.write(`  OutputPath: ${fullPath}`);

    let dxfContent = this.generateRawFlatPatternDxf(part, settings);

    if (mirror) {
      Logger.write('  Aplicando espejo horizontal al DXF via DxfMirror...');
      dxfContent = DxfMirror.mirrorHorizontal(dxfContent, fileName);
    }

    if (settings.embedPropertiesInDxf) {
      Logger.write('  [Post-Process] Ejecutando inyector de metadatos nativos...');
      dxfContent = DxfDocumentPropertiesInjector.injectProperties(dxfContent, part, mirror);
    }

    const layersToClean = [...INVENTOR_CLEAN_LAYERS];
    if (!settings.includeBendLines) {
      layersToClean.push('BendLines');
    }
    if (!settings.includeBendAnnotations) {
      layersToClean.push('IV_BEND_ANOTATION', 'BendAnnotations');
    }

    const cleaned = DxfLayerCleaner.deepCleanLayers(dxfContent, layersToClean);
    dxfContent = cleaned.content;

    const sizeBytes = new Blob([dxfContent]).size;
    Logger.write(`  Archivo creado con éxito: ${fullPath} (${sizeBytes} bytes)`);
    Logger.write(`=== FIN ExportToDxf EXCELENTE: ${part.fileName} ===`);

    return {
      partUniqueId: part.uniqueId,
      fileName,
      folderPath,
      fullPath,
      content: dxfContent,
      sizeBytes,
      mirrored: mirror,
    };
  }

  private static appendPolyline(
    lines: string[],
    layer: string,
    pts: Array<[number, number]>,
    closed: boolean,
  ): void {
    lines.push('0', 'LWPOLYLINE', '8', layer, '90', String(pts.length), '70', closed ? '1' : '0');
    for (const [x, y] of pts) {
      lines.push('10', x.toFixed(4), '20', y.toFixed(4));
    }
  }

  private static appendLine(
    lines: string[],
    layer: string,
    x1: number,
    y1: number,
    x2: number,
    y2: number,
  ): void {
    lines.push(
      '0',
      'LINE',
      '8',
      layer,
      '10',
      x1.toFixed(4),
      '20',
      y1.toFixed(4),
      '11',
      x2.toFixed(4),
      '21',
      y2.toFixed(4),
    );
  }

  private static appendCircle(
    lines: string[],
    layer: string,
    cx: number,
    cy: number,
    r: number,
  ): void {
    lines.push(
      '0',
      'CIRCLE',
      '8',
      layer,
      '10',
      cx.toFixed(4),
      '20',
      cy.toFixed(4),
      '40',
      r.toFixed(4),
    );
  }
}
