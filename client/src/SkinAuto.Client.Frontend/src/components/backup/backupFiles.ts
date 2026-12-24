export const BACKUP_EXTENSION = '.encb';

export const BACKUP_FILENAME = `skinauto-device-backup${BACKUP_EXTENSION}`;

interface SaveFilePickerWindow {
  showSaveFilePicker?: (options: {
    suggestedName?: string;
    types?: { description?: string; accept: Record<string, string[]> }[];
  }) => Promise<{
    createWritable: () => Promise<{ write: (data: Blob) => Promise<void>; close: () => Promise<void> }>;
  }>;
}

// Prompts the user for a location via the native Save dialog when the runtime supports it (WebView2/Chromium),
// otherwise falls back to a plain download. Returns false if the user cancelled the dialog.
export interface SaveFileType {
  description: string;
  mime: string;
  extension: string;
}

const BACKUP_FILE_TYPE: SaveFileType = {
  description: 'Encrypted backup',
  mime: 'application/octet-stream',
  extension: BACKUP_EXTENSION
};

// Content can be a producer, and should be when making it takes a request: the picker has to open while the click's
// user activation still holds, which lapses after a few seconds. Fetching first used to lose it on a slow export, and
// the dialog was then refused without a word - the button looked dead.
export async function saveBlob(
  content: Blob | (() => Promise<Blob>),
  filename: string,
  type: SaveFileType = BACKUP_FILE_TYPE
): Promise<boolean> {
  const produce = () => (content instanceof Blob ? Promise.resolve(content) : content());
  const picker = (window as unknown as SaveFilePickerWindow).showSaveFilePicker;
  if (typeof picker === 'function') {
    let handle: Awaited<ReturnType<typeof picker>> | null = null;
    try {
      handle = await picker({
        suggestedName: filename,
        types: [{ description: type.description, accept: { [type.mime]: [type.extension] } }]
      });
    } catch (error) {
      if (error instanceof DOMException && error.name === 'AbortError') {
        return false;
      }
      // Any other failure (permission, unsupported) falls back to a normal download.
    }

    if (handle) {
      const blob = await produce();
      const writable = await handle.createWritable();
      await writable.write(blob);
      await writable.close();
      return true;
    }
  }

  downloadBlob(await produce(), filename);
  return true;
}

export function downloadBlob(blob: Blob, filename: string): void {
  const url = URL.createObjectURL(blob);
  const anchor = document.createElement('a');
  anchor.href = url;
  anchor.download = filename;
  document.body.appendChild(anchor);
  anchor.click();
  anchor.remove();
  URL.revokeObjectURL(url);
}

export function fileToBase64(file: File): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => {
      const result = reader.result as string;
      resolve(result.slice(result.indexOf(',') + 1));
    };
    reader.onerror = () => reject(reader.error ?? new Error('Could not read the file.'));
    reader.readAsDataURL(file);
  });
}
