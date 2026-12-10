import { DxfPair, parseDxfPairs, serializeDxfPairs } from './DxfParser';
import { Logger } from './Logger';

/**
 * Port of DxfMirror.vb:
 * Applies horizontal mirror (flip X -> -X) across ENTITIES and BLOCKS.
 * Handles LINE, ARC, CIRCLE, LWPOLYLINE, POLYLINE, INSERT, TEXT, MTEXT, ATTRIB, SPLINE, DIMENSION, ELLIPSE.
 */
export class DxfMirror {
  public static mirrorHorizontal(dxfContent: string, fileNameLabel = 'flat_pattern.dxf'): string {
    Logger.write(`  [DxfMirror] Aplicando espejo horizontal a: ${fileNameLabel}`);

    const pairs = parseDxfPairs(dxfContent);

    let headerStart = -1;
    let headerEnd = -1;
    let entitiesStart = -1;
    let entitiesEnd = -1;
    let blocksStart = -1;
    let blocksEnd = -1;

    for (let i = 0; i < pairs.length - 1; i++) {
      if (pairs[i].code === 0 && pairs[i].value.trim() === 'SECTION') {
        if (i + 1 < pairs.length && pairs[i + 1].code === 2) {
          const sectionName = pairs[i + 1].value.trim().toUpperCase();
          if (sectionName === 'HEADER') {
            headerStart = i + 2;
          } else if (sectionName === 'ENTITIES') {
            entitiesStart = i + 2;
          } else if (sectionName === 'BLOCKS') {
            blocksStart = i + 2;
          }
        }
      }

      if (pairs[i].code === 0 && pairs[i].value.trim() === 'ENDSEC') {
        if (headerStart >= 0 && headerEnd < 0 && i > headerStart) {
          headerEnd = i - 1;
        } else if (entitiesStart >= 0 && entitiesEnd < 0 && i > entitiesStart) {
          entitiesEnd = i - 1;
        } else if (blocksStart >= 0 && blocksEnd < 0 && i > blocksStart) {
          blocksEnd = i - 1;
        }
      }
    }

    if (entitiesStart < 0) {
      Logger.write('  [DxfMirror] No se encontró sección ENTITIES, procesando todo el archivo');
      entitiesStart = 0;
      entitiesEnd = pairs.length - 1;
    }

    if (entitiesStart >= 0 && entitiesEnd >= entitiesStart) {
      this.processSection(pairs, entitiesStart, entitiesEnd);
    }

    if (blocksStart >= 0 && blocksEnd >= blocksStart) {
      this.processSection(pairs, blocksStart, blocksEnd);
    }

    Logger.write('  [DxfMirror] Espejo aplicado correctamente');
    return serializeDxfPairs(pairs);
  }

  private static processSection(pairs: DxfPair[], startIdx: number, endIdx: number): void {
    let i = startIdx;
    while (i <= endIdx) {
      if (pairs[i].code === 0) {
        const entityType = pairs[i].value.trim().toUpperCase();
        const entityStart = i;
        const entityEnd = this.findEntityEnd(pairs, i, endIdx);

        switch (entityType) {
          case 'LINE':
            this.processLine(pairs, entityStart, entityEnd);
            break;
          case 'ARC':
            this.processArc(pairs, entityStart, entityEnd);
            break;
          case 'CIRCLE':
            this.processCircle(pairs, entityStart, entityEnd);
            break;
          case 'LWPOLYLINE':
            this.processLwPolyline(pairs, entityStart, entityEnd);
            break;
          case 'POLYLINE':
            this.processPolyline(pairs, entityStart, entityEnd);
            break;
          case 'INSERT':
            this.processInsert(pairs, entityStart, entityEnd);
            break;
          case 'TEXT':
          case 'MTEXT':
          case 'ATTRIB':
            this.processText(pairs, entityStart, entityEnd);
            break;
          case 'SPLINE':
            this.processSpline(pairs, entityStart, entityEnd);
            break;
          case 'DIMENSION':
            this.processDimension(pairs, entityStart, entityEnd);
            break;
          case 'ELLIPSE':
            this.processEllipse(pairs, entityStart, entityEnd);
            break;
        }

        i = entityEnd + 1;
      } else {
        i += 1;
      }
    }
  }

  private static findEntityEnd(pairs: DxfPair[], startIdx: number, maxIdx: number): number {
    for (let i = startIdx + 1; i <= maxIdx; i++) {
      if (pairs[i].code === 0) {
        return i - 1;
      }
    }
    return maxIdx;
  }

  private static processLine(pairs: DxfPair[], startIdx: number, endIdx: number): void {
    this.invertX(pairs, startIdx, endIdx, 10);
    this.invertX(pairs, startIdx, endIdx, 11);
  }

  private static processArc(pairs: DxfPair[], startIdx: number, endIdx: number): void {
    this.invertX(pairs, startIdx, endIdx, 10);

    let startAngleIdx = -1;
    let endAngleIdx = -1;
    let startAngle = 0;
    let endAngle = 0;

    for (let i = startIdx; i <= endIdx; i++) {
      if (pairs[i].code === 50) {
        startAngleIdx = i;
        startAngle = Number.parseFloat(pairs[i].value) || 0;
      } else if (pairs[i].code === 51) {
        endAngleIdx = i;
        endAngle = Number.parseFloat(pairs[i].value) || 0;
      }
    }

    if (startAngleIdx >= 0 && endAngleIdx >= 0) {
      const newStart = this.normalizeAngle(180.0 - endAngle);
      const newEnd = this.normalizeAngle(180.0 - startAngle);
      pairs[startAngleIdx] = { code: 50, value: newStart.toFixed(6) };
      pairs[endAngleIdx] = { code: 51, value: newEnd.toFixed(6) };
    }
  }

  private static processCircle(pairs: DxfPair[], startIdx: number, endIdx: number): void {
    this.invertX(pairs, startIdx, endIdx, 10);
  }

  private static processLwPolyline(pairs: DxfPair[], startIdx: number, endIdx: number): void {
    for (let i = startIdx; i <= endIdx; i++) {
      if (pairs[i].code === 10 || pairs[i].code === 42) {
        this.invertValue(pairs, i);
      }
    }
  }

  private static processPolyline(pairs: DxfPair[], startIdx: number, endIdx: number): void {
    let i = startIdx;
    while (i <= endIdx) {
      if (pairs[i].code === 0) {
        const subType = pairs[i].value.trim().toUpperCase();
        if (subType === 'VERTEX') {
          this.invertX(pairs, i, endIdx, 10);
          const vertexEnd = this.findEntityEnd(pairs, i, endIdx);
          i = vertexEnd + 1;
        } else {
          i += 1;
        }
      } else {
        i += 1;
      }
    }
  }

  private static processInsert(pairs: DxfPair[], startIdx: number, endIdx: number): void {
    this.invertX(pairs, startIdx, endIdx, 10);

    for (let i = startIdx; i <= endIdx; i++) {
      if (pairs[i].code === 50) {
        const angle = Number.parseFloat(pairs[i].value);
        if (Number.isFinite(angle)) {
          pairs[i] = { code: 50, value: this.normalizeAngle(180.0 - angle).toFixed(6) };
        }
      } else if (pairs[i].code === 41) {
        this.invertValue(pairs, i);
      }
    }
  }

  private static processText(pairs: DxfPair[], startIdx: number, endIdx: number): void {
    this.invertX(pairs, startIdx, endIdx, 10);
    for (let i = startIdx; i <= endIdx; i++) {
      if (pairs[i].code === 50) {
        const angle = Number.parseFloat(pairs[i].value);
        if (Number.isFinite(angle)) {
          pairs[i] = { code: 50, value: this.normalizeAngle(180.0 - angle).toFixed(6) };
        }
      }
    }
    this.invertX(pairs, startIdx, endIdx, 11);
  }

  private static processSpline(pairs: DxfPair[], startIdx: number, endIdx: number): void {
    for (let i = startIdx; i <= endIdx; i++) {
      if (pairs[i].code === 10 || pairs[i].code === 11) {
        this.invertValue(pairs, i);
      }
    }
  }

  private static processDimension(pairs: DxfPair[], startIdx: number, endIdx: number): void {
    for (let i = startIdx; i <= endIdx; i++) {
      if (pairs[i].code >= 10 && pairs[i].code <= 15) {
        this.invertValue(pairs, i);
      } else if (pairs[i].code === 50) {
        const angle = Number.parseFloat(pairs[i].value);
        if (Number.isFinite(angle)) {
          pairs[i] = { code: 50, value: this.normalizeAngle(180.0 - angle).toFixed(6) };
        }
      }
    }
  }

  private static processEllipse(pairs: DxfPair[], startIdx: number, endIdx: number): void {
    this.invertX(pairs, startIdx, endIdx, 10);
    this.invertX(pairs, startIdx, endIdx, 11);
  }

  private static invertX(pairs: DxfPair[], startIdx: number, endIdx: number, code: number): void {
    for (let i = startIdx; i <= endIdx; i++) {
      if (pairs[i].code === code) {
        this.invertValue(pairs, i);
        return;
      }
    }
  }

  private static invertValue(pairs: DxfPair[], idx: number): void {
    const val = Number.parseFloat(pairs[idx].value);
    if (Number.isFinite(val)) {
      const inverted = val === 0 ? 0 : -val;
      pairs[idx] = { code: pairs[idx].code, value: String(inverted) };
    }
  }

  private static normalizeAngle(angle: number): number {
    let a = angle;
    while (a < 0) a += 360;
    while (a >= 360) a -= 360;
    return a;
  }
}
