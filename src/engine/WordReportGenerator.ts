import {
  AlignmentType,
  Document,
  ImageRun,
  Packer,
  Paragraph,
  Table,
  TableCell,
  TableRow,
  TextRun,
  WidthType,
} from 'docx';
import { ExportSettings, SheetMetalPart } from '../models/types';
import { DxfExporter } from './DxfExporter';
import { parseDxfForPreview } from './DxfParser';

function renderDxfToPngBytes(dxfContent: string): Uint8Array | null {
  try {
    const parsed = parseDxfForPreview(dxfContent);
    const width = 160;
    const height = 110;
    const pad = 10;

    const canvas = document.createElement('canvas');
    canvas.width = width;
    canvas.height = height;
    const ctx = canvas.getContext('2d');
    if (!ctx) return null;

    ctx.fillStyle = '#ffffff';
    ctx.fillRect(0, 0, width, height);

    const scaleX = (width - pad * 2) / parsed.bounds.width;
    const scaleY = (height - pad * 2) / parsed.bounds.height;
    const scale = Math.min(scaleX, scaleY);

    const offsetX = (width - parsed.bounds.width * scale) / 2 - parsed.bounds.minX * scale;
    const offsetY = (height - parsed.bounds.height * scale) / 2 + parsed.bounds.maxY * scale;

    const tx = (x: number) => x * scale + offsetX;
    const ty = (y: number) => offsetY - y * scale;

    for (const ent of parsed.entities) {
      const layerUpper = ent.layer.toUpperCase();
      if (layerUpper.includes('BEND')) {
        ctx.strokeStyle = '#dc2626';
        ctx.setLineDash([4, 3]);
      } else if (layerUpper.includes('INTERIOR')) {
        ctx.strokeStyle = '#2563eb';
        ctx.setLineDash([]);
      } else {
        ctx.strokeStyle = '#0f172a';
        ctx.setLineDash([]);
      }
      ctx.lineWidth = 1.4;

      if (ent.type === 'LINE') {
        ctx.beginPath();
        ctx.moveTo(tx(ent.x1), ty(ent.y1));
        ctx.lineTo(tx(ent.x2), ty(ent.y2));
        ctx.stroke();
      } else if (ent.type === 'CIRCLE') {
        ctx.beginPath();
        ctx.arc(tx(ent.cx), ty(ent.cy), Math.max(1.5, ent.r * scale), 0, Math.PI * 2);
        ctx.stroke();
      } else if (ent.type === 'LWPOLYLINE' && ent.points.length > 0) {
        ctx.beginPath();
        ctx.moveTo(tx(ent.points[0].x), ty(ent.points[0].y));
        for (let k = 1; k < ent.points.length; k++) {
          ctx.lineTo(tx(ent.points[k].x), ty(ent.points[k].y));
        }
        if (ent.closed) ctx.closePath();
        ctx.stroke();
      }
    }

    const dataUrl = canvas.toDataURL('image/png');
    const base64 = dataUrl.split(',')[1];
    const binary = atob(base64);
    const bytes = new Uint8Array(binary.length);
    for (let i = 0; i < binary.length; i++) {
      bytes[i] = binary.charCodeAt(i);
    }
    return bytes;
  } catch {
    return null;
  }
}

/**
 * Port of WordReportGenerator.vb using docx (OpenXML):
 * Produces a 9-column report with Preview, Description, Material, Thickness,
 * Flat Length, Flat Width, Part Number, Model State, Quantity.
 */
export class WordReportGenerator {
  public static async generateReportBlob(
    parts: SheetMetalPart[],
    settings: ExportSettings,
  ): Promise<Blob> {
    const headers = [
      'Preview',
      'Description',
      'Material',
      'Thickness',
      'Flat Length',
      'Flat Width',
      'Part Number',
      'Model State',
      'Quantity',
    ];

    const headerRow = new TableRow({
      children: headers.map(
        (text) =>
          new TableCell({
            shading: { fill: 'E2E8F0' },
            children: [
              new Paragraph({
                children: [new TextRun({ text, bold: true, size: 18 })],
              }),
            ],
          }),
      ),
    });

    const dataRows = parts.map((part) => {
      const dxf = DxfExporter.generateRawFlatPatternDxf(part, settings);
      const pngBytes = renderDxfToPngBytes(dxf);

      const previewChildren: Paragraph[] = pngBytes
        ? [
            new Paragraph({
              alignment: AlignmentType.CENTER,
              children: [
                new ImageRun({
                  data: pngBytes,
                  transformation: { width: 96, height: 66 },
                  type: 'png',
                }),
              ],
            }),
          ]
        : [new Paragraph('-')];

      const cells = [
        new TableCell({ children: previewChildren }),
        new TableCell({ children: [new Paragraph(part.description || '-')] }),
        new TableCell({ children: [new Paragraph(part.material || '-')] }),
        new TableCell({ children: [new Paragraph(part.thickness.toFixed(2))] }),
        new TableCell({ children: [new Paragraph(part.flatPatternLength.toFixed(2))] }),
        new TableCell({ children: [new Paragraph(part.flatPatternWidth.toFixed(2))] }),
        new TableCell({ children: [new Paragraph(part.partNumber || '-')] }),
        new TableCell({ children: [new Paragraph(part.modelStateName || 'primary')] }),
        new TableCell({ children: [new Paragraph(String(part.quantity))] }),
      ];

      return new TableRow({ children: cells });
    });

    const doc = new Document({
      sections: [
        {
          children: [
            new Paragraph({
              alignment: AlignmentType.CENTER,
              spacing: { after: 300 },
              children: [
                new TextRun({
                  text: 'Sheet Metal Parts Report',
                  bold: true,
                  size: 36,
                }),
              ],
            }),
            new Table({
              width: { size: 100, type: WidthType.PERCENTAGE },
              rows: [headerRow, ...dataRows],
            }),
          ],
        },
      ],
    });

    return Packer.toBlob(doc);
  }
}
