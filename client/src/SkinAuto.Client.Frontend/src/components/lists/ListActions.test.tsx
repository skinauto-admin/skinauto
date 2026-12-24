import { cleanup, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { getGetProfilesQueryKey } from '../../api/generated/profiles/profiles';
import { profile } from '../../test/fixtures';
import { capture, fail, respond } from '../../test/http';
import { renderWithClient } from '../../test/renderWithClient';
import { ListActions } from './ListActions';

const saveBlob = vi.hoisted(() =>
  vi.fn<(content: Blob | (() => Promise<Blob>), fileName: string) => Promise<boolean>>(async (content) => {
    if (typeof content === 'function') await content();
    return true;
  })
);
vi.mock('../backup/backupFiles', () => ({ saveBlob }));

afterEach(() => {
  cleanup();
  saveBlob.mockClear();
});

const listFile = JSON.stringify({ kind: 'buying', version: 1, items: [{}, {}, {}] });

function renderActions(empty = false) {
  const onClear = vi.fn();
  const view = renderWithClient(<ListActions list="buying" empty={empty} onClear={onClear} />);
  view.queryClient.setQueryData(getGetProfilesQueryKey(), [profile({ name: 'Main account', viewed: true })]);
  return { onClear, ...view };
}

async function chooseFile(text: string, name = 'skinauto-buying.json') {
  await userEvent.upload(
    screen.getByLabelText('Replace this list with one from a file'),
    new File([text], name, { type: 'application/json' })
  );
}

describe('ListActions', () => {
  it('saves the list under a file name that says which list and profile it is', async () => {
    respond('/api/buying/export', {});
    renderActions();

    await userEvent.click(screen.getByRole('button', { name: 'Export' }));

    await waitFor(() => expect(saveBlob).toHaveBeenCalled());
    expect(saveBlob.mock.calls[0][1]).toMatch(/^skinauto-buying-Main-account-\d{4}-\d{2}-\d{2}\.json$/);
  });

  it('says why when the export fails', async () => {
    fail('/api/buying/export', 'offline');
    renderActions();

    await userEvent.click(screen.getByRole('button', { name: 'Export' }));

    expect(await screen.findByRole('alert')).toHaveTextContent("Couldn't export the list: offline");
    await userEvent.click(screen.getByRole('button', { name: 'Dismiss' }));
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('offers only Import on an empty list', () => {
    renderActions(true);

    expect(screen.queryByRole('button', { name: 'Export' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Clear all' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Import' })).toBeInTheDocument();
  });

  it('replaces the list with the chosen file after confirming', async () => {
    const imported = capture('/api/buying/import', 'post', { count: 3 });
    renderActions();

    await chooseFile(listFile);
    expect(await screen.findByText(/The 3 items in skinauto-buying\.json will replace everything/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Replace list' }));

    await waitFor(() => expect(imported).toEqual([JSON.parse(listFile)]));
    await waitFor(() => expect(screen.queryByText('Replace the whole list?')).not.toBeInTheDocument());
  });

  it('keeps the confirm open with the reason when the file is refused', async () => {
    fail('/api/buying/import', 'This is a selling list - import it on the selling page.', 422, 'post');
    renderActions();

    await chooseFile('not json');
    expect(await screen.findByText(/The items in skinauto-buying\.json will replace everything/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Replace list' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('This is a selling list');
    expect(screen.getByText('Replace the whole list?')).toBeInTheDocument();
  });

  it('touches nothing when the import is cancelled', async () => {
    const imported = capture('/api/buying/import', 'post', { count: 3 });
    renderActions();

    await chooseFile(listFile);
    await userEvent.click(await screen.findByRole('button', { name: 'Cancel' }));

    expect(imported).toHaveLength(0);
  });

  it('hands Clear all to the panel, which owns its confirm', async () => {
    const { onClear } = renderActions();

    await userEvent.click(screen.getByRole('button', { name: 'Clear all' }));

    expect(onClear).toHaveBeenCalled();
  });
});
