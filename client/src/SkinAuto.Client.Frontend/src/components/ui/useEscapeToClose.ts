import { useEffect, useRef } from 'react';

// Esc is how a dialog closes besides its own buttons. Clicking the backdrop deliberately does not: these dialogs are forms,
// and a text selection dragged out of a field ended as a click on the backdrop and threw the form away. Desktop dialogs
// never close on an outside click either. Off while `disabled`, matching a Cancel button greyed out mid-save.
export function useEscapeToClose(onClose: () => void, disabled = false) {
  const latest = useRef(onClose);
  useEffect(() => {
    latest.current = onClose;
  });

  useEffect(() => {
    if (disabled) {
      return;
    }

    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        latest.current();
      }
    };
    document.addEventListener('keydown', onKeyDown);
    return () => document.removeEventListener('keydown', onKeyDown);
  }, [disabled]);
}
