import React, { useEffect, useId, useRef, useState } from 'react';
import { HelpCircle } from 'lucide-react';

/**
 * (?) button that explains a screen or section in place. The text is rendered only while open, so it never
 * duplicates the page's own wording for screen readers or tests. Closes on Esc and on a click outside.
 */
export const HelpTip: React.FC<{ text: string; className?: string }> = ({ text, className = '' }) => {
  const [open, setOpen] = useState(false);
  const id = useId();
  const ref = useRef<HTMLSpanElement>(null);

  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') setOpen(false);
    };
    const onClick = (e: MouseEvent) => {
      if (ref.current && !ref.current.contains(e.target as Node)) setOpen(false);
    };
    document.addEventListener('keydown', onKey);
    document.addEventListener('mousedown', onClick);
    return () => {
      document.removeEventListener('keydown', onKey);
      document.removeEventListener('mousedown', onClick);
    };
  }, [open]);

  return (
    <span ref={ref} className={`relative inline-flex align-middle print:hidden ${className}`}>
      <button
        type="button"
        aria-label="Yardım"
        aria-expanded={open}
        aria-controls={open ? id : undefined}
        onClick={() => setOpen((v) => !v)}
        className="inline-flex items-center justify-center rounded-full text-gray-400 hover:text-gray-700 focus:outline-none focus-visible:ring-2 focus-visible:ring-[#F5C518]"
      >
        <HelpCircle className="w-4 h-4" aria-hidden="true" />
      </button>
      {open && (
        <span
          id={id}
          role="note"
          className="absolute left-0 top-6 z-40 w-72 rounded-xl border border-gray-200 bg-white p-3 text-xs font-normal leading-relaxed text-gray-700 shadow-lg"
        >
          {text}
        </span>
      )}
    </span>
  );
};
