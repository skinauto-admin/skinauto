import { afterEach, describe, expect, it, vi } from 'vitest';
import { downloadBlob, fileToBase64, saveBlob } from './backupFiles';

afterEach(() => {
  vi.restoreAllMocks();
  delete (window as unknown as { showSaveFilePicker?: unknown }).showSaveFilePicker;
});

describe('downloadBlob', () => {
  it('creates an anchor, clicks it, and revokes the object url', () => {
    const createUrl = vi.fn(() => 'blob:fake');
    const revokeUrl = vi.fn();
    Object.defineProperty(URL, 'createObjectURL', { configurable: true, value: createUrl });
    Object.defineProperty(URL, 'revokeObjectURL', { configurable: true, value: revokeUrl });
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {});

    downloadBlob(new Blob(['x']), 'file.encb');

    const anchor = click.mock.contexts[0] as HTMLAnchorElement;
    expect(anchor).toHaveAttribute('download', 'file.encb');
    expect(anchor).toHaveAttribute('href', 'blob:fake');
    expect(anchor).not.toBeInTheDocument();
    expect(revokeUrl).toHaveBeenCalledWith('blob:fake');
  });
});

describe('fileToBase64', () => {
  it('reads a file and strips the data-url prefix', async () => {
    const file = new File(['abc'], 'backup.encb');

    const base64 = await fileToBase64(file);

    expect(base64).toBe(btoa('abc'));
  });
});

describe('saveBlob', () => {
  it('writes through the native save picker when available', async () => {
    const write = vi.fn().mockResolvedValue(undefined);
    const close = vi.fn().mockResolvedValue(undefined);
    const createWritable = vi.fn().mockResolvedValue({ write, close });
    const showSaveFilePicker = vi.fn().mockResolvedValue({ createWritable });
    (window as unknown as { showSaveFilePicker: unknown }).showSaveFilePicker = showSaveFilePicker;
    const blob = new Blob(['x']);

    const saved = await saveBlob(blob, 'device.encb');

    expect(saved).toBe(true);
    expect(showSaveFilePicker).toHaveBeenCalledWith(expect.objectContaining({ suggestedName: 'device.encb' }));
    expect(write).toHaveBeenCalledWith(blob);
    expect(close).toHaveBeenCalled();
  });

  it('opens the picker before producing the content, so a slow export keeps the click', async () => {
    const order: string[] = [];
    const createWritable = vi
      .fn()
      .mockResolvedValue({ write: vi.fn().mockResolvedValue(undefined), close: vi.fn().mockResolvedValue(undefined) });
    (window as unknown as { showSaveFilePicker: unknown }).showSaveFilePicker = vi.fn(async () => {
      order.push('picker');
      return { createWritable };
    });

    await saveBlob(async () => {
      order.push('produce');
      return new Blob(['x']);
    }, 'device.encb');

    expect(order).toEqual(['picker', 'produce']);
  });

  it('does not produce the content when the user cancels the picker', async () => {
    (window as unknown as { showSaveFilePicker: unknown }).showSaveFilePicker = vi
      .fn()
      .mockRejectedValue(new DOMException('cancelled', 'AbortError'));
    const produce = vi.fn();

    expect(await saveBlob(produce, 'device.encb')).toBe(false);
    expect(produce).not.toHaveBeenCalled();
  });

  it('returns false when the user cancels the picker', async () => {
    const showSaveFilePicker = vi.fn().mockRejectedValue(new DOMException('cancelled', 'AbortError'));
    (window as unknown as { showSaveFilePicker: unknown }).showSaveFilePicker = showSaveFilePicker;

    expect(await saveBlob(new Blob(['x']), 'device.encb')).toBe(false);
  });

  it('falls back to a download when the picker is unavailable', async () => {
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {});
    Object.defineProperty(URL, 'createObjectURL', { configurable: true, value: vi.fn(() => 'blob:x') });
    Object.defineProperty(URL, 'revokeObjectURL', { configurable: true, value: vi.fn() });

    expect(await saveBlob(new Blob(['x']), 'device.encb')).toBe(true);
    expect(click).toHaveBeenCalled();
  });
});
