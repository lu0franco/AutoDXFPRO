export interface DxfPair {
  code: number;
  value: string;
}

export interface DxfParsedGeometry {
  entities: DxfRenderEntity[];
  layers: string[];
  summaryInfo: Record<string, string>;
  bounds: {
    minX: number;
    minY: number;
    maxX: number;
    maxY: number;
    width: number;
    height: number;
  };
}

export type DxfRenderEntity =
  | { type: 'LINE'; layer: string; x1: number; y1: number; x2: number; y2: number }
  | { type: 'CIRCLE'; layer: string; cx: number; cy: number; r: number }
  | {
      type: 'ARC';
      layer: string;
      cx: number;
      cy: number;
      r: number;
      startAngle: number;
      endAngle: number;
    }
  | {
      type: 'LWPOLYLINE';
      layer: string;
      closed: boolean;
      points: Array<{ x: number; y: number }>;
    }
  | { type: 'TEXT'; layer: string; x: number; y: number; text: string; height: number };

export function parseDxfPairs(dxfContent: string): DxfPair[] {
  const lines = dxfContent.replace(/\r\n/g, '\n').replace(/\r/g, '\n').split('\n');
  const pairs: DxfPair[] = [];
  let idx = 0;

  while (idx < lines.length) {
    const codeLine = lines[idx].trim();
    if (codeLine.length === 0 && idx + 1 >= lines.length) {
      break;
    }
    const code = Number.parseInt(codeLine, 10);
    if (!Number.isNaN(code) && /^\s*-?\d+\s*$/.test(lines[idx]) && idx + 1 < lines.length) {
      pairs.push({ code, value: lines[idx + 1] });
      idx += 2;
    } else {
      idx += 1;
    }
  }

  return pairs;
}

export function serializeDxfPairs(pairs: DxfPair[]): string {
  const out: string[] = [];
  for (const pair of pairs) {
    out.push(String(pair.code));
    out.push(pair.value);
  }
  return out.join('\n') + '\n';
}

export function parseDxfForPreview(dxfContent: string): DxfParsedGeometry {
  const pairs = parseDxfPairs(dxfContent);
  const entities: DxfRenderEntity[] = [];
  const layerSet = new Set<string>();
  const summaryInfo: Record<string, string> = {};

  let inEntities = false;
  let inTables = false;
  let inObjects = false;

  let i = 0;
  while (i < pairs.length) {
    const p = pairs[i];

    if (p.code === 0 && p.value.trim() === 'SECTION') {
      const next = pairs[i + 1];
      if (next && next.code === 2) {
        const sec = next.value.trim().toUpperCase();
        inEntities = sec === 'ENTITIES';
        inTables = sec === 'TABLES';
        inObjects = sec === 'OBJECTS';
      }
      i += 2;
      continue;
    }

    if (p.code === 0 && p.value.trim() === 'ENDSEC') {
      inEntities = false;
      inTables = false;
      inObjects = false;
      i += 1;
      continue;
    }

    if (inTables && p.code === 0 && p.value.trim().toUpperCase() === 'LAYER') {
      let j = i + 1;
      while (j < pairs.length && pairs[j].code !== 0) {
        if (pairs[j].code === 2) {
          layerSet.add(pairs[j].value.trim());
        }
        j++;
      }
      i = j;
      continue;
    }

    if (inObjects && p.code === 0 && p.value.trim().toUpperCase() === 'SUMMARYINFO') {
      let j = i + 1;
      const values1000: string[] = [];
      while (j < pairs.length && pairs[j].code !== 0) {
        if (pairs[j].code === 1000) {
          values1000.push(pairs[j].value.trim());
        }
        j++;
      }
      for (let k = 0; k + 1 < values1000.length; k += 2) {
        summaryInfo[values1000[k]] = values1000[k + 1];
      }
      i = j;
      continue;
    }

    if (inEntities && p.code === 0) {
      const entityType = p.value.trim().toUpperCase();
      let j = i + 1;
      while (j < pairs.length && pairs[j].code !== 0) {
        j++;
      }
      const slice = pairs.slice(i + 1, j);
      const getStr = (code: number, fallback = '') =>
        slice.find((x) => x.code === code)?.value.trim() ?? fallback;
      const getNum = (code: number, fallback = 0) => {
        const raw = slice.find((x) => x.code === code)?.value;
        const parsed = raw !== undefined ? Number.parseFloat(raw) : Number.NaN;
        return Number.isFinite(parsed) ? parsed : fallback;
      };

      const layer = getStr(8, '0');
      layerSet.add(layer);

      if (entityType === 'LINE') {
        entities.push({
          type: 'LINE',
          layer,
          x1: getNum(10),
          y1: getNum(20),
          x2: getNum(11),
          y2: getNum(21),
        });
      } else if (entityType === 'CIRCLE') {
        entities.push({
          type: 'CIRCLE',
          layer,
          cx: getNum(10),
          cy: getNum(20),
          r: getNum(40, 1),
        });
      } else if (entityType === 'ARC') {
        entities.push({
          type: 'ARC',
          layer,
          cx: getNum(10),
          cy: getNum(20),
          r: getNum(40, 1),
          startAngle: getNum(50, 0),
          endAngle: getNum(51, 90),
        });
      } else if (entityType === 'LWPOLYLINE') {
        const points: Array<{ x: number; y: number }> = [];
        let pendingX: number | null = null;
        for (const item of slice) {
          if (item.code === 10) {
            pendingX = Number.parseFloat(item.value);
          } else if (item.code === 20 && pendingX !== null) {
            const y = Number.parseFloat(item.value);
            if (Number.isFinite(pendingX) && Number.isFinite(y)) {
              points.push({ x: pendingX, y });
            }
            pendingX = null;
          }
        }
        const flags = Number.parseInt(getStr(70, '0'), 10);
        entities.push({
          type: 'LWPOLYLINE',
          layer,
          closed: (flags & 1) === 1,
          points,
        });
      } else if (entityType === 'TEXT' || entityType === 'MTEXT') {
        entities.push({
          type: 'TEXT',
          layer,
          x: getNum(10),
          y: getNum(20),
          text: getStr(1, ''),
          height: getNum(40, 4),
        });
      }

      i = j;
      continue;
    }

    i += 1;
  }

  let minX = Number.POSITIVE_INFINITY;
  let minY = Number.POSITIVE_INFINITY;
  let maxX = Number.NEGATIVE_INFINITY;
  let maxY = Number.NEGATIVE_INFINITY;

  const expand = (x: number, y: number) => {
    if (!Number.isFinite(x) || !Number.isFinite(y)) return;
    if (x < minX) minX = x;
    if (y < minY) minY = y;
    if (x > maxX) maxX = x;
    if (y > maxY) maxY = y;
  };

  for (const ent of entities) {
    if (ent.type === 'LINE') {
      expand(ent.x1, ent.y1);
      expand(ent.x2, ent.y2);
    } else if (ent.type === 'CIRCLE' || ent.type === 'ARC') {
      expand(ent.cx - ent.r, ent.cy - ent.r);
      expand(ent.cx + ent.r, ent.cy + ent.r);
    } else if (ent.type === 'LWPOLYLINE') {
      for (const pt of ent.points) expand(pt.x, pt.y);
    } else if (ent.type === 'TEXT') {
      expand(ent.x, ent.y);
    }
  }

  if (!Number.isFinite(minX)) {
    minX = 0;
    minY = 0;
    maxX = 100;
    maxY = 100;
  }

  return {
    entities,
    layers: Array.from(layerSet),
    summaryInfo,
    bounds: {
      minX,
      minY,
      maxX,
      maxY,
      width: Math.max(0.01, maxX - minX),
      height: Math.max(0.01, maxY - minY),
    },
  };
}
