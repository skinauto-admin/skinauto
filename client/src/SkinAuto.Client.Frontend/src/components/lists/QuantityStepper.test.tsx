import { act, cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { QuantityStepper } from './QuantityStepper';

beforeEach(() => vi.useFakeTimers({ shouldAdvanceTime: true }));

afterEach(() => {
  cleanup();
  vi.useRealTimers();
});

function renderStepper(value = 2) {
  const onCommit = vi.fn();
  const view = render(<QuantityStepper name="AK-47" value={value} title="Remaining" onCommit={onCommit} />);
  return { onCommit, ...view };
}

const input = () => screen.getByRole<HTMLInputElement>('textbox', { name: 'Quantity of AK-47' });

async function advance(ms: number) {
  await act(async () => {
    await vi.advanceTimersByTimeAsync(ms);
  });
}

describe('QuantityStepper', () => {
  it('collapses quick clicks into one write of the final count', async () => {
    const { onCommit } = renderStepper(2);

    fireEvent.click(screen.getByRole('button', { name: 'One more AK-47' }));
    fireEvent.click(screen.getByRole('button', { name: 'One more AK-47' }));
    fireEvent.click(screen.getByRole('button', { name: 'One more AK-47' }));

    expect(input()).toHaveValue('5');
    expect(onCommit).not.toHaveBeenCalled();
    await advance(500);
    expect(onCommit).toHaveBeenCalledTimes(1);
    expect(onCommit).toHaveBeenCalledWith(5);
  });

  it('never steps below zero', () => {
    renderStepper(0);

    expect(screen.getByRole('button', { name: 'One fewer AK-47' })).toBeDisabled();
  });

  it('commits a typed count on Enter without waiting', () => {
    const { onCommit } = renderStepper(2);

    fireEvent.change(input(), { target: { value: '12' } });
    fireEvent.keyDown(input(), { key: 'Enter' });

    expect(onCommit).toHaveBeenCalledWith(12);
  });

  it('drops the edit on Escape', async () => {
    const { onCommit } = renderStepper(2);

    fireEvent.change(input(), { target: { value: '9' } });
    fireEvent.keyDown(input(), { key: 'Escape' });
    await advance(500);

    expect(onCommit).not.toHaveBeenCalled();
    expect(input()).toHaveValue('2');
  });

  it('reverts something that is not a count when focus leaves', async () => {
    const { onCommit } = renderStepper(2);

    fireEvent.change(input(), { target: { value: '' } });
    fireEvent.blur(input());
    await advance(500);

    expect(onCommit).not.toHaveBeenCalled();
    expect(input()).toHaveValue('2');
  });

  it('follows the count the bot moves while nothing is being edited', () => {
    const { rerender } = renderStepper(2);

    rerender(<QuantityStepper name="AK-47" value={1} title="Remaining" onCommit={vi.fn()} />);

    expect(input()).toHaveValue('1');
  });

  it('selects the whole count on focus so typing replaces it', () => {
    renderStepper(12);

    fireEvent.focus(input());

    expect(input().selectionStart).toBe(0);
    expect(input().selectionEnd).toBe(2);
  });

  // The rows are virtualised, so scrolling one away unmounts it mid-edit.
  it('still writes a pending edit when the row unmounts', () => {
    const { onCommit, unmount } = renderStepper(2);

    fireEvent.click(screen.getByRole('button', { name: 'One fewer AK-47' }));
    unmount();

    expect(onCommit).toHaveBeenCalledWith(1);
  });
});
