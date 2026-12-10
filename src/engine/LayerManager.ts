import { LayerConfiguration, LayerType } from '../models/types';

export const DEFAULT_LAYERS: LayerConfiguration[] = [
  {
    layerName: 'Geometry',
    type: LayerType.Geometry,
    color: '#000000',
    isVisible: true,
    lineType: 'Continuous',
    lineWeight: 0.25,
  },
  {
    layerName: 'InteriorGeometry',
    type: LayerType.InteriorGeometry,
    color: '#0000ff',
    isVisible: true,
    lineType: 'Continuous',
    lineWeight: 0.18,
  },
  {
    layerName: 'BendLines',
    type: LayerType.BendLines,
    color: '#ff0000',
    isVisible: true,
    lineType: 'DASHED',
    lineWeight: 0.18,
  },
  {
    layerName: 'BendAnnotations',
    type: LayerType.BendAnnotations,
    color: '#008000',
    isVisible: true,
    lineType: 'Continuous',
    lineWeight: 0.13,
  },
  {
    layerName: 'ToolCenterPoints',
    type: LayerType.ToolCenterPoints,
    color: '#ff00ff',
    isVisible: true,
    lineType: 'Continuous',
    lineWeight: 0.25,
  },
  {
    layerName: 'Threads',
    type: LayerType.Threads,
    color: '#00bfbf',
    isVisible: true,
    lineType: 'Continuous',
    lineWeight: 0.18,
  },
  {
    layerName: 'Text',
    type: LayerType.Text,
    color: '#ca8a04',
    isVisible: true,
    lineType: 'Continuous',
    lineWeight: 0.25,
  },
  {
    layerName: 'Construction',
    type: LayerType.Construction,
    color: '#808080',
    isVisible: true,
    lineType: 'DASHED',
    lineWeight: 0.13,
  },
];

export const INVENTOR_CLEAN_LAYERS = [
  'IV_ARC_CENTERS',
  'IV_BENDS',
  'IV_TANGENT',
  'IV_BEND',
  'IV_BEND_DOWN',
];
