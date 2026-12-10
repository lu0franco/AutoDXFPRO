import { ExportSettings, SheetMetalPart } from '../models/types';
import { DxfExporter } from './DxfExporter';
import { DxfMirror } from './DxfMirror';
import { DxfLayerCleaner } from './DxfLayerCleaner';
import { DxfParsedGeometry, parseDxfForPreview } from './DxfParser';
import { INVENTOR_CLEAN_LAYERS } from './LayerManager';

export interface CortePlacedPart {
  part: SheetMetalPart;
  labelSuffix: '' | '_DER' | '_IZQ';
  materialPlano: string;
  cantidadUsada: number;
  widthMm: number;
  heightMm: number;
  centerXMm: number;
  centerYMm: number;
  parsed: DxfParsedGeometry;
}

export interface CorteMatrixCell {
  thicknessMm: number;
  thicknessLabel: string;
  material: string;
  xMm: number;
  yTopMm: number;
  widthMm: number;
  heightMm: number;
  items: CortePlacedPart[];
}

export interface CorteMatrixLayout {
  projectCode: string;
  assemblyQty: number;
  materials: string[];
  thicknesses: Array<{ value: number; label: string; heightMm: number }>;
  colWidthsMm: Record<string, number>;
  leftColWidthMm: number;
  topRowHeightMm: number;
  totalWidthMm: number;
  totalHeightMm: number;
  cells: CorteMatrixCell[];
}

export function formatThicknessLabel(thk: number): string {
  const rounded = Math.round(thk * 100) / 100;
  if (Math.abs(rounded - Math.round(rounded)) < 0.01) {
    return `${Math.round(rounded)}mm`;
  }
  return `${Number(rounded.toFixed(2))}mm`;
}

export function normalizeMaterialKey(part: SheetMetalPart): string {
  const raw = part.material?.trim() || part.materialPlano?.trim();
  return raw ? raw.toUpperCase() : 'SIN MATERIAL';
}

export function buildCorteMatrixLayout(
  parts: SheetMetalPart[],
  settings: ExportSettings,
  projectCode = 'OT-26323',
  assemblyQty = 1,
): CorteMatrixLayout {
  interface RawCellEntry {
    part: SheetMetalPart;
    labelSuffix: '' | '_DER' | '_IZQ';
    material: string;
    thickness: number;
    materialPlano: string;
    cantidadUsada: number;
    parsed: DxfParsedGeometry;
    widthMm: number;
    heightMm: number;
  }

  const entries: RawCellEntry[] = [];

  const cleanLayers = [...INVENTOR_CLEAN_LAYERS, 'IV_BEND_ANOTATION'];

  for (const part of parts) {
    // If part is a grouped child and parent handles _DER/_IZQ, keep child if standalone or handle cleanly:
    const pushVariant = (mirrored: boolean, suffix: '' | '_DER' | '_IZQ', qty: number) => {
      let dxf = DxfExporter.generateRawFlatPatternDxf(part, settings);
      if (mirrored) {
        dxf = DxfMirror.mirrorHorizontal(dxf, part.fileName);
      }
      dxf = DxfLayerCleaner.deepCleanLayers(dxf, cleanLayers).content;
      const parsed = parseDxfForPreview(dxf);

      entries.push({
        part,
        labelSuffix: suffix,
        material: normalizeMaterialKey(part),
        thickness: Math.round(part.thickness * 100) / 100,
        materialPlano: (part.materialPlano || part.material || 'SIN MATERIAL').trim(),
        cantidadUsada: qty,
        parsed,
        widthMm: Math.max(40, parsed.bounds.width),
        heightMm: Math.max(30, parsed.bounds.height),
      });
    };

    if (!part.isMaster) {
      // Mirrored child part has its own quantity
      pushVariant(true, '', part.quantity);
    } else if (part.espejado && part.childParts.length === 0) {
      pushVariant(false, '_DER', part.cantidadDerecha || part.quantity);
      pushVariant(true, '_IZQ', part.cantidadIzquierda || part.quantity);
    } else {
      pushVariant(false, '', part.cantidadDerecha > 0 ? part.cantidadDerecha : part.quantity);
    }
  }

  const materials = Array.from(new Set(entries.map((e) => e.material))).sort((a, b) =>
    a.localeCompare(b),
  );
  const thicknessValues = Array.from(new Set(entries.map((e) => e.thickness))).sort(
    (a, b) => a - b,
  );

  // Constants in mm (1:1 scale, matching DwgCorteGenerator.vb cm * 10)
  const leftColWidthMm = 550;
  const topRowHeightMm = 420;
  const cellPadXMm = 220;
  const cellPadYMm = 180;
  const partGapXMm = 250;
  const labelHeadroomMm = 450;
  const minColWidthMm = 1200;
  const minRowHeightMm = 900;

  const colWidthsMm: Record<string, number> = {};
  for (const mat of materials) {
    let maxW = minColWidthMm;
    for (const thk of thicknessValues) {
      const cellEntries = entries.filter((e) => e.material === mat && e.thickness === thk);
      if (cellEntries.length > 0) {
        const sumW = cellEntries.reduce((acc, c) => acc + c.widthMm, 0);
        const neededW = cellPadXMm * 2 + sumW + Math.max(0, cellEntries.length - 1) * partGapXMm;
        if (neededW > maxW) maxW = neededW;
      }
    }
    colWidthsMm[mat] = maxW;
  }

  const thicknesses = thicknessValues.map((val) => {
    let maxH = minRowHeightMm;
    for (const mat of materials) {
      const cellEntries = entries.filter((e) => e.material === mat && e.thickness === val);
      if (cellEntries.length > 0) {
        const maxPartH = Math.max(...cellEntries.map((c) => c.heightMm));
        const neededH = cellPadYMm * 2 + maxPartH + labelHeadroomMm;
        if (neededH > maxH) maxH = neededH;
      }
    }
    return {
      value: val,
      label: formatThicknessLabel(val),
      heightMm: maxH,
    };
  });

  const totalWidthMm =
    leftColWidthMm + materials.reduce((acc, mat) => acc + colWidthsMm[mat], 0);
  const totalHeightMm =
    topRowHeightMm + thicknesses.reduce((acc, t) => acc + t.heightMm, 0);

  const cells: CorteMatrixCell[] = [];
  let yCursor = totalHeightMm - topRowHeightMm;

  for (const thk of thicknesses) {
    let xCursor = leftColWidthMm;
    for (const mat of materials) {
      const cellW = colWidthsMm[mat];
      const cellEntries = entries.filter(
        (e) => e.material === mat && e.thickness === thk.value,
      );

      const placed: CortePlacedPart[] = [];
      if (cellEntries.length > 0) {
        const totalContentW =
          cellEntries.reduce((acc, c) => acc + c.widthMm, 0) +
          Math.max(0, cellEntries.length - 1) * partGapXMm;
        let partX = xCursor + Math.max(cellPadXMm, (cellW - totalContentW) / 2);
        const centerY =
          yCursor -
          thk.heightMm +
          cellPadYMm +
          (thk.heightMm - cellPadYMm * 2 - labelHeadroomMm) / 2;

        for (const item of cellEntries) {
          placed.push({
            part: item.part,
            labelSuffix: item.labelSuffix,
            materialPlano: item.materialPlano,
            cantidadUsada: item.cantidadUsada,
            widthMm: item.widthMm,
            heightMm: item.heightMm,
            centerXMm: partX + item.widthMm / 2,
            centerYMm: centerY,
            parsed: item.parsed,
          });
          partX += item.widthMm + partGapXMm;
        }
      }

      cells.push({
        thicknessMm: thk.value,
        thicknessLabel: thk.label,
        material: mat,
        xMm: xCursor,
        yTopMm: yCursor,
        widthMm: cellW,
        heightMm: thk.heightMm,
        items: placed,
      });

      xCursor += cellW;
    }
    yCursor -= thk.heightMm;
  }

  return {
    projectCode,
    assemblyQty,
    materials,
    thicknesses,
    colWidthsMm,
    leftColWidthMm,
    topRowHeightMm,
    totalWidthMm,
    totalHeightMm,
    cells,
  };
}

/**
 * Exports the entire 1:1 CORTE Matrix Table as a ready-to-open AutoCAD DXF layout
 * (can be opened directly in AutoCAD / Inventor and saved as .dwg).
 */
export function exportCorteMatrixToDxf(layout: CorteMatrixLayout): string {
  const lines: string[] = [];
  const p = (code: number, val: string | number) => lines.push(String(code), String(val));

  p(0, 'SECTION');
  p(2, 'HEADER');
  p(9, '$ACADVER');
  p(1, 'AC1015');
  p(9, '$INSUNITS');
  p(70, 4);
  p(0, 'ENDSEC');

  p(0, 'SECTION');
  p(2, 'ENTITIES');

  const addLine = (layer: string, x1: number, y1: number, x2: number, y2: number) => {
    p(0, 'LINE');
    p(8, layer);
    p(10, x1.toFixed(3));
    p(20, y1.toFixed(3));
    p(11, x2.toFixed(3));
    p(21, y2.toFixed(3));
  };

  const addText = (layer: string, x: number, y: number, height: number, text: string) => {
    p(0, 'TEXT');
    p(8, layer);
    p(10, x.toFixed(3));
    p(20, y.toFixed(3));
    p(40, height.toFixed(2));
    p(72, 1); // center
    p(11, x.toFixed(3));
    p(21, y.toFixed(3));
    p(1, text);
  };

  // Horizontal grid lines
  let yLine = layout.totalHeightMm;
  addLine('TABLA_CORTE', 0, yLine, layout.totalWidthMm, yLine);
  yLine -= layout.topRowHeightMm;
  addLine('TABLA_CORTE', 0, yLine, layout.totalWidthMm, yLine);
  for (const thk of layout.thicknesses) {
    yLine -= thk.heightMm;
    addLine('TABLA_CORTE', 0, yLine, layout.totalWidthMm, yLine);
  }

  // Vertical grid lines
  let xLine = 0;
  addLine('TABLA_CORTE', xLine, 0, xLine, layout.totalHeightMm);
  xLine += layout.leftColWidthMm;
  addLine('TABLA_CORTE', xLine, 0, xLine, layout.totalHeightMm);
  for (const mat of layout.materials) {
    xLine += layout.colWidthsMm[mat];
    addLine('TABLA_CORTE', xLine, 0, xLine, layout.totalHeightMm);
  }

  // Top-left OT cell
  addText(
    'CorteStyle',
    layout.leftColWidthMm / 2,
    layout.totalHeightMm - layout.topRowHeightMm * 0.42,
    45,
    layout.projectCode,
  );
  addText(
    'CorteStyle',
    layout.leftColWidthMm / 2,
    layout.totalHeightMm - layout.topRowHeightMm * 0.65,
    45,
    `CANT: ${layout.assemblyQty}`,
  );

  // Material column headers
  let xHeader = layout.leftColWidthMm;
  for (const mat of layout.materials) {
    const w = layout.colWidthsMm[mat];
    addText(
      'CorteStyle',
      xHeader + w / 2,
      layout.totalHeightMm - layout.topRowHeightMm / 2,
      48,
      `MATERIAL: ${mat}`,
    );
    xHeader += w;
  }

  // Thickness row headers
  let yRow = layout.totalHeightMm - layout.topRowHeightMm;
  for (const thk of layout.thicknesses) {
    addText('CorteStyle', layout.leftColWidthMm / 2, yRow - thk.heightMm / 2, 48, thk.label);
    yRow -= thk.heightMm;
  }

  // Placed part geometries & iLogic labels
  for (const cell of layout.cells) {
    for (const item of cell.items) {
      const b = item.parsed.bounds;
      const geoCenterX = (b.minX + b.maxX) / 2;
      const geoCenterY = (b.minY + b.maxY) / 2;
      const dx = item.centerXMm - geoCenterX;
      const dy = item.centerYMm - geoCenterY;

      for (const ent of item.parsed.entities) {
        if (ent.type === 'LINE') {
          addLine(ent.layer, ent.x1 + dx, ent.y1 + dy, ent.x2 + dx, ent.y2 + dy);
        } else if (ent.type === 'CIRCLE') {
          p(0, 'CIRCLE');
          p(8, ent.layer);
          p(10, (ent.cx + dx).toFixed(3));
          p(20, (ent.cy + dy).toFixed(3));
          p(40, ent.r.toFixed(3));
        } else if (ent.type === 'LWPOLYLINE' && ent.points.length > 0) {
          p(0, 'LWPOLYLINE');
          p(8, ent.layer);
          p(90, ent.points.length);
          p(70, ent.closed ? 1 : 0);
          for (const pt of ent.points) {
            p(10, (pt.x + dx).toFixed(3));
            p(20, (pt.y + dy).toFixed(3));
          }
        }
      }

      const labelBaseY = item.centerYMm + item.heightMm / 2 + 55;
      const labelLines = [
        `${item.part.partNumber}${item.labelSuffix}`,
        item.part.description || '-',
        '1 : 1',
        item.materialPlano,
        `CANT: ${item.cantidadUsada}`,
      ];
      labelLines.forEach((txt, idx) => {
        const lineY = labelBaseY + (labelLines.length - 1 - idx) * 58;
        addText('CorteStyle', item.centerXMm, lineY, 42, txt);
      });
    }
  }

  p(0, 'ENDSEC');
  p(0, 'EOF');
  return lines.join('\n') + '\n';
}
