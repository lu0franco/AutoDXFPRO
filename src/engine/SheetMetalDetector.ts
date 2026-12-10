import { MirrorDetectionSource, SheetMetalPart } from '../models/types';
import { Logger } from './Logger';

export interface RawPartOccurrence {
  fileName: string;
  fullPath: string;
  partNumber: string;
  description: string;
  stockNumber: string;
  material: string;
  materialPlano?: string;
  thickness: number;
  declaredThickness?: number;
  modelStateName?: string;
  isMirrorPattern?: boolean;
  derivedFromPartNumber?: string;
  flatPatternLength?: number;
  flatPatternWidth?: number;
  featureShape?: SheetMetalPart['featureShape'];
  dxfSource?: string;
}

/**
 * Port of SheetMetalDetector.vb:
 * - Deduplicates occurrences by UniqueId (FullPath|ModelStateName)
 * - Detects mirrored parts via MirrorPattern, FileName (_MIR/-MIR/ MIR), or PartNumber suffix
 * - Groups mirrored children under their Master part (matching PartNumberOriginal & ModelStateName)
 * - Computes CantidadDerecha & CantidadIzquierda and ThicknessMismatch warnings
 */
export class SheetMetalDetector {
  public static stripMir(value: string): string {
    return value
      .replace(/_MIR/gi, '')
      .replace(/-MIR/gi, '')
      .replace(/ MIR/gi, '')
      .replace(/MIR$/gi, '')
      .trim();
  }

  public static processOccurrences(occurrences: RawPartOccurrence[]): SheetMetalPart[] {
    Logger.write('=== INICIO BUSQUEDA DE PIEZAS DE CHAPA ===');

    const flatParts: SheetMetalPart[] = occurrences.map((occ) => {
      const activeModelState =
        occ.modelStateName && occ.modelStateName.trim().length > 0
          ? occ.modelStateName.trim()
          : 'primary';
      const isModelState = activeModelState.toLowerCase() !== 'primary';
      const partNumber = occ.partNumber || occ.fileName.replace(/\.[^/.]+$/, '');

      let espejado = false;
      let detectSource: MirrorDetectionSource = '';

      if (occ.isMirrorPattern) {
        espejado = true;
        detectSource = 'MirrorPattern';
      }

      if (!espejado) {
        const nameUpper = occ.fileName.toUpperCase();
        if (
          nameUpper.includes('_MIR.') ||
          nameUpper.includes('-MIR.') ||
          nameUpper.includes(' MIR.')
        ) {
          espejado = true;
          detectSource = 'FileName';
        }
      }

      if (!espejado && partNumber) {
        const pnUpper = partNumber.toUpperCase();
        if (
          pnUpper.endsWith('_MIR') ||
          pnUpper.endsWith('-MIR') ||
          pnUpper.endsWith(' MIR') ||
          pnUpper.endsWith('MIR')
        ) {
          espejado = true;
          detectSource = 'PartNumber';
        }
      }

      const partNumberOriginal = espejado
        ? occ.derivedFromPartNumber || this.stripMir(partNumber)
        : '';

      const thicknessMismatch =
        occ.declaredThickness !== undefined &&
        Math.abs(occ.declaredThickness - occ.thickness) > 0.15;

      const mismatchMsg = thicknessMismatch
        ? `Espesor modelo (${occ.thickness.toFixed(1)}mm) != iProperty (${occ.declaredThickness?.toFixed(1)}mm)`
        : '';

      const uniqueId = `${occ.fullPath}|${activeModelState}`;

      const part: SheetMetalPart = {
        uniqueId,
        fileName: occ.fileName,
        fullPath: occ.fullPath,
        quantity: 1,
        thickness: occ.thickness,
        material: occ.material || 'Generic',
        materialPlano: occ.materialPlano || occ.material || '',
        partNumber,
        description: occ.description || '',
        stockNumber: occ.stockNumber || partNumber,
        hasFlatPattern: Boolean(occ.flatPatternLength && occ.flatPatternWidth),
        flatPatternLength: occ.flatPatternLength ?? 0,
        flatPatternWidth: occ.flatPatternWidth ?? 0,
        largoPlano: occ.flatPatternLength ?? 0,
        anchoPlano: occ.flatPatternWidth ?? 0,
        cantidadIzquierda: espejado ? 1 : 0,
        cantidadDerecha: espejado ? 0 : 1,
        espejado,
        espejadoDetectadoPor: detectSource,
        isSelected: true,
        thicknessMismatch,
        thicknessMismatchMessage: mismatchMsg,
        isMaster: true,
        isExpanded: false,
        childParts: [],
        partNumberOriginal,
        modelStateName: activeModelState,
        isModelState,
        dxfSource: occ.dxfSource,
        featureShape: occ.featureShape ?? 'bracket',
      };

      Logger.write(
        `  [Detector] Encontrada chapa: ${part.fileName} | Estado: ${part.modelStateName} | PN: ${part.partNumber}`,
      );
      return part;
    });

    Logger.write(`  Piezas encontradas antes de deduplicar: ${flatParts.length}`);
    const uniqueParts = this.deduplicateByUniqueId(flatParts);
    Logger.write(`  Piezas después de deduplicar: ${uniqueParts.length}`);

    // Hierarchical grouping (mirrors grouped under masters)
    const masterParts: SheetMetalPart[] = [];

    for (const p of uniqueParts) {
      if (p.espejado && p.partNumberOriginal) {
        const master = masterParts.find(
          (m) => m.partNumber === p.partNumberOriginal && m.modelStateName === p.modelStateName,
        );

        if (master) {
          p.isMaster = false;
          master.childParts.push(p);
          master.cantidadIzquierda += p.quantity;
          master.espejado = true;
          Logger.write(
            `  [Agrupación] Añadida pieza espejada ${p.fileName} (${p.modelStateName}) como hija de ${master.fileName}`,
          );
        } else {
          masterParts.push(p);
        }
      } else {
        masterParts.push(p);
      }
    }

    for (const master of masterParts) {
      if (master.childParts.length > 0) {
        master.cantidadDerecha = master.quantity;
      }
    }

    Logger.write(
      `=== FIN BUSQUEDA DE PIEZAS DE CHAPA (Resultado: ${masterParts.length} maestras) ===`,
    );
    return masterParts;
  }

  private static deduplicateByUniqueId(parts: SheetMetalPart[]): SheetMetalPart[] {
    const map = new Map<string, SheetMetalPart>();

    for (const p of parts) {
      const existing = map.get(p.uniqueId);
      if (!existing) {
        map.set(p.uniqueId, { ...p, childParts: [...p.childParts] });
      } else {
        existing.quantity += 1;
        if (existing.espejado) {
          existing.cantidadIzquierda += 1;
        } else {
          existing.cantidadDerecha += 1;
        }
      }
    }

    return Array.from(map.values());
  }
}
