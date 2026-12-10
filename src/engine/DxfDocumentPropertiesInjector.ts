import { SheetMetalPart } from '../models/types';
import { DxfPair, parseDxfPairs, serializeDxfPairs } from './DxfParser';
import { Logger } from './Logger';

/**
 * Port of DxfDocumentPropertiesInjector.vb:
 * Injects SUMMARYINFO / AcDbDatabaseSummaryInfo native DXF metadata into SECTION OBJECTS.
 */
export class DxfDocumentPropertiesInjector {
  public static injectProperties(
    dxfContent: string,
    part: SheetMetalPart,
    isCurrentFileMirrored: boolean,
  ): string {
    Logger.write(
      `  [DxfDocProps] Inyectando propiedades en: ${part.fileName} (IsCurrentMirror=${isCurrentFileMirrored})`,
    );

    const pairs = parseDxfPairs(dxfContent);

    let objectsStartIdx = -1;
    let objectsEndIdx = -1;

    for (let i = 0; i < pairs.length; i++) {
      if (pairs[i].code === 0 && pairs[i].value.trim() === 'SECTION') {
        if (i + 1 < pairs.length && pairs[i + 1].code === 2 && pairs[i + 1].value.trim() === 'OBJECTS') {
          objectsStartIdx = i;
        }
      } else if (pairs[i].code === 0 && pairs[i].value.trim() === 'ENDSEC') {
        if (objectsStartIdx !== -1 && objectsEndIdx === -1 && i > objectsStartIdx) {
          objectsEndIdx = i;
          break;
        }
      }
    }

    if (objectsStartIdx === -1) {
      let eofIdx = -1;
      for (let i = pairs.length - 1; i >= 0; i--) {
        if (pairs[i].code === 0 && pairs[i].value.trim() === 'EOF') {
          eofIdx = i;
          break;
        }
      }
      if (eofIdx === -1) eofIdx = pairs.length;

      const newObjects: DxfPair[] = [
        { code: 0, value: 'SECTION' },
        { code: 2, value: 'OBJECTS' },
        { code: 0, value: 'ENDSEC' },
      ];
      pairs.splice(eofIdx, 0, ...newObjects);
      objectsStartIdx = eofIdx;
      objectsEndIdx = eofIdx + 2;
    }

    let summaryInfoStart = -1;
    let summaryInfoEnd = -1;

    for (let i = objectsStartIdx; i <= objectsEndIdx; i++) {
      if (pairs[i].code === 0 && pairs[i].value.trim() === 'SUMMARYINFO') {
        summaryInfoStart = i;
        for (let j = i + 1; j <= objectsEndIdx; j++) {
          if (pairs[j].code === 0) {
            summaryInfoEnd = j - 1;
            break;
          }
        }
        if (summaryInfoEnd === -1) summaryInfoEnd = objectsEndIdx - 1;
        break;
      }
    }

    if (summaryInfoStart !== -1 && summaryInfoEnd !== -1) {
      const removeCount = summaryInfoEnd - summaryInfoStart + 1;
      pairs.splice(summaryInfoStart, removeCount);
      objectsEndIdx -= removeCount;
    }

    const propertiesList = this.getProperties(part, isCurrentFileMirrored);
    const metadataPairs: DxfPair[] = [];

    for (const [key, value] of propertiesList) {
      const safeValue = !value || value.trim().length === 0 ? '-' : value.trim();
      metadataPairs.push({ code: 1000, value: key });
      metadataPairs.push({ code: 1000, value: safeValue });
    }

    if (metadataPairs.length > 0) {
      const newSummaryInfo: DxfPair[] = [
        { code: 0, value: 'SUMMARYINFO' },
        { code: 5, value: 'FFF1' },
        { code: 100, value: 'AcDbDatabaseSummaryInfo' },
        ...metadataPairs,
      ];
      pairs.splice(objectsEndIdx, 0, ...newSummaryInfo);
    }

    Logger.write('  [DxfDocProps] Inyección de metadatos finalizada con éxito.');
    return serializeDxfPairs(pairs);
  }

  private static getProperties(
    part: SheetMetalPart,
    isCurrentFileMirrored: boolean,
  ): Array<[string, string]> {
    let cantidadUsada = 0;
    if (part.espejado) {
      cantidadUsada = isCurrentFileMirrored ? part.cantidadIzquierda : part.cantidadDerecha;
    } else {
      cantidadUsada = part.quantity;
    }

    return [
      ['PartNumber', part.partNumber || ''],
      ['StockNumber', part.stockNumber || ''],
      ['MODEL_STATE', part.modelStateName || 'primary'],
      ['MATERIAL_PLANO', part.materialPlano || part.material || ''],
      ['CANTIDAD_USADA', String(cantidadUsada)],
    ];
  }
}
