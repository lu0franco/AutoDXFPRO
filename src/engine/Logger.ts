import { LogEntry } from '../models/types';

type Listener = (entries: LogEntry[]) => void;

class AppLogger {
  private entries: LogEntry[] = [];
  private listeners: Set<Listener> = new Set();
  private nextId = 1;

  public write(message: string, level?: LogEntry['level']): void {
    const inferredLevel: LogEntry['level'] =
      level ??
      (message.includes('ERROR') || message.includes('Error')
        ? 'error'
        : message.includes('Éxito') || message.includes('con éxito') || message.includes('EXCELENTE')
          ? 'success'
          : message.includes('Advertencia') || message.includes('No se encontró')
            ? 'warn'
            : 'info');

    const now = new Date();
    const timestamp = now.toTimeString().slice(0, 8);
    this.entries = [
      ...this.entries,
      {
        id: this.nextId++,
        timestamp,
        message,
        level: inferredLevel,
      },
    ];
    this.notify();
  }

  public clear(): void {
    this.entries = [];
    this.notify();
  }

  public getEntries(): LogEntry[] {
    return this.entries;
  }

  public subscribe(listener: Listener): () => void {
    this.listeners.add(listener);
    listener(this.entries);
    return () => {
      this.listeners.delete(listener);
    };
  }

  private notify(): void {
    for (const listener of this.listeners) {
      listener(this.entries);
    }
  }
}

export const Logger = new AppLogger();
