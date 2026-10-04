// =========================================================================
// Spondere UI - Mock Data
// Static data for Step 1 shell. No backend connection.
// =========================================================================

export type StreamStatus = 'idle' | 'running' | 'completed' | 'failed';

export interface MockStream {
  id: string;
  name: string;
  status: StreamStatus;
  isActive: boolean;
}

export interface MockInstance {
  id: string;
  name: string;
  isExpanded: boolean;
  isRunning: boolean;
  streams: MockStream[];
}

export interface MockViewport {
  id: string;
  displayName: string;
  icon: string;
  context: 'stream' | 'instance' | 'standalone';
  instanceName: string;
  streamName: string;
  streamId: string;
  streamStatus: StreamStatus;
}

export interface MockStatusBar {
  engineRunning: boolean;
  globalSeqCount: number;
  hitlMode: string;
  version: string;
}

export const mockInstances: MockInstance[] = [
  {
    id: 'inst-1',
    name: 'Doc Writer',
    isExpanded: true,
    isRunning: true,
    streams: [
      { id: 'str-1', name: 'Draft chapter 4', status: 'running', isActive: true },
      { id: 'str-2', name: 'Review pass', status: 'idle', isActive: false },
    ],
  },
  {
    id: 'inst-2',
    name: 'Code Reviewer',
    isExpanded: false,
    isRunning: false,
    streams: [
      { id: 'str-4', name: 'PR #142 review', status: 'completed', isActive: false },
      { id: 'str-5', name: 'Security sweep', status: 'idle', isActive: false },
    ],
  },
  {
    id: 'inst-3',
    name: 'Research Scout',
    isExpanded: false,
    isRunning: true,
    streams: [
      { id: 'str-6', name: 'Blog post draft', status: 'idle', isActive: false },
    ],
  },
];

export const mockViewports: MockViewport[] = [
  {
    id: 'vp-1',
    displayName: 'Draft chapter 4',
    icon: 'MessageSquare',
    context: 'stream',
    instanceName: 'Doc Writer',
    streamName: 'Draft chapter 4',
    streamId: 'str-1',
    streamStatus: 'running',
  },
  {
    id: 'vp-2',
    displayName: 'PR #142 review',
    icon: 'MessageSquare',
    context: 'stream',
    instanceName: 'Code Reviewer',
    streamName: 'PR #142 review',
    streamId: 'str-4',
    streamStatus: 'completed',
  },
];

export const mockStatusBar: MockStatusBar = {
  engineRunning: false,
  globalSeqCount: 0,
  hitlMode: 'auto',
  version: '0.1.0',
};

export const mockAvatar = {
  initials: 'MT',
};

// Stream status to color mapping (matches Avalonia converters)
export const streamStatusColors: Record<StreamStatus, string> = {
  idle: 'var(--color-hairline-strong)',
  running: 'var(--color-primary)',
  completed: 'var(--color-info)',
  failed: 'var(--color-danger)',
};

export const streamStatusLabels: Record<StreamStatus, string> = {
  idle: 'Idle',
  running: 'Running',
  completed: 'Completed',
  failed: 'Failed',
};