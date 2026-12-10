export enum LayerType {
  Geometry = 'Geometry',
  InteriorGeometry = 'InteriorGeometry',
  BendLines = 'BendLines',
  BendAnnotations = 'BendAnnotations',
  ToolCenterPoints = 'ToolCenterPoints',
  Threads = 'Threads',
  Text = 'Text',
  Construction = 'Construction',
}

export interface LayerConfiguration {
  layerName: string;
  type: LayerType;
  color: string;
  isVisible: boolean;
  lineType: string;
  lineWeight: number;
}

export interface ExportSettings {
  includeBendLines: boolean;
  includeBendAnnotations: boolean;
  splineToArc: boolean;
  tolerance: number;
  dxfVersion: 'R12' | '2000' | '2010' | '2018';
  layerMapping: 'Default' | 'LaserClean' | 'Custom';
  embedPropertiesInDxf: boolean;
  outputFolder: string;
  createSubfoldersByThickness: boolean;
  createSubfoldersByMaterial: boolean;
  fileNamingTemplate: string;
}

export type MirrorDetectionSource =
  | ''
  | 'FileName'
  | 'MirrorPattern'
  | 'PartNumber'
  | 'Transform'
  | 'iProperty'
  | 'Derived'
  | 'Manual';

export interface SheetMetalPart {
  uniqueId: string;
  fileName: string;
  fullPath: string;
  quantity: number;
  thickness: number;
  material: string;
  materialPlano: string;
  partNumber: string;
  description: string;
  stockNumber: string;
  hasFlatPattern: boolean;
  flatPatternLength: number;
  flatPatternWidth: number;
  largoPlano: number;
  anchoPlano: number;
  cantidadIzquierda: number;
  cantidadDerecha: number;
  espejado: boolean;
  espejadoDetectadoPor: MirrorDetectionSource;
  isSelected: boolean;
  thicknessMismatch: boolean;
  thicknessMismatchMessage: string;
  isMaster: boolean;
  isExpanded: boolean;
  childParts: SheetMetalPart[];
  partNumberOriginal: string;
  modelStateName: string;
  isModelState: boolean;
  // Web-specific fields for DXF content & alignment
  dxfSource?: string;
  isAlignedLongestEdge?: boolean;
  featureShape?: 'bracket' | 'plate' | 'channel' | 'gusset' | 'cover';
}

export interface ExportedDxfFile {
  partUniqueId: string;
  fileName: string;
  folderPath: string;
  fullPath: string;
  content: string;
  sizeBytes: number;
  mirrored: boolean;
}

export interface LogEntry {
  id: number;
  timestamp: string;
  message: string;
  level: 'info' | 'warn' | 'error' | 'success';
}
