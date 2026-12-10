import { DxfPair, parseDxfPairs, serializeDxfPairs } from './DxfParser';
import { Logger } from './Logger';

/**
 * Port of DxfLayerCleaner.vb:
 * Radically removes specified layer definitions from TABLES and all entities assigned to those layers.
 */
export class DxfLayerCleaner {
  public static deepCleanLayers(
    dxfContent: string,
    layerNames: string[],
  ): { content: string; removedPairsCount: number } {
    Logger.write(`  [DxfLayerCleaner] Limpieza profunda de capas: ${layerNames.join(', ')}`);

    const targetLayers = new Set(layerNames.map((n) => n.trim().toUpperCase()));
    const pairs = parseDxfPairs(dxfContent);
    const toRemove = new Set<number>();

    // FASE 1: Eliminar las definiciones de capa en la sección TABLES
    let i = 0;
    while (i < pairs.length - 2) {
      if (pairs[i].code === 0 && pairs[i].value.trim().toUpperCase() === 'LAYER') {
        const layerBlockEnd = this.findNextZeroCode(pairs, i);
        let isTargetLayer = false;

        for (let j = i; j <= layerBlockEnd; j++) {
          if (pairs[j].code === 2 && targetLayers.has(pairs[j].value.trim().toUpperCase())) {
            isTargetLayer = true;
            break;
          }
        }

        if (isTargetLayer) {
          for (let j = i; j <= layerBlockEnd; j++) {
            toRemove.add(j);
          }
        }
        i = layerBlockEnd + 1;
      } else {
        i += 1;
      }
    }

    // FASE 2: Eliminar cualquier entidad remanente asignada a esas capas (código 8)
    i = 0;
    while (i < pairs.length - 1) {
      if (pairs[i].code === 8 && targetLayers.has(pairs[i].value.trim().toUpperCase())) {
        const entityStart = this.findPreviousZeroCode(pairs, i);
        const entityEnd = this.findNextZeroCode(pairs, i);

        for (let j = entityStart; j <= entityEnd; j++) {
          toRemove.add(j);
        }
        i = entityEnd + 1;
      } else {
        i += 1;
      }
    }

    if (toRemove.size === 0) {
      Logger.write('  [DxfLayerCleaner] No se encontraron rastros de las capas especificadas.');
      return { content: dxfContent, removedPairsCount: 0 };
    }

    const filtered = pairs.filter((_, idx) => !toRemove.has(idx));
    Logger.write(
      `  [DxfLayerCleaner] Éxito: Capas eliminadas por completo de las tablas y entidades (${toRemove.size} pares removidos).`,
    );

    return {
      content: serializeDxfPairs(filtered),
      removedPairsCount: toRemove.size,
    };
  }

  private static findNextZeroCode(pairs: DxfPair[], startIdx: number): number {
    for (let i = startIdx + 1; i < pairs.length; i++) {
      if (pairs[i].code === 0) {
        return i - 1;
      }
    }
    return pairs.length - 1;
  }

  private static findPreviousZeroCode(pairs: DxfPair[], startIdx: number): number {
    for (let i = startIdx - 1; i >= 0; i--) {
      if (pairs[i].code === 0) {
        return i;
      }
    }
    return 0;
  }
}
