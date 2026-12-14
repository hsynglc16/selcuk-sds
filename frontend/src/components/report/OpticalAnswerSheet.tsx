import React from 'react';
import { OPTICAL_OPTIONS, type OpticalRow, type OpticalRowStatus } from '../../lib/opticalSheet';

interface OpticalAnswerSheetProps {
  rows: OpticalRow[];
  bookletType?: string | null;
}

const ROWS_PER_COLUMN = 20;

/** Keeps the fills in the printout: browsers drop background colours by default. */
const exactColors: React.CSSProperties = { printColorAdjust: 'exact', WebkitPrintColorAdjust: 'exact' };

const STATUS_MARK: Record<OpticalRowStatus, { symbol: string; label: string; className: string }> = {
  correct: { symbol: '✓', label: 'Doğru', className: 'text-emerald-700' },
  wrong: { symbol: '✗', label: 'Yanlış', className: 'text-red-700' },
  empty: { symbol: 'B', label: 'Boş', className: 'text-gray-600' },
  multi: { symbol: 'Ç', label: 'Çift / okunamayan işaret', className: 'text-amber-700' },
  cancelled: { symbol: 'İ', label: 'İptal edilen soru', className: 'text-gray-500' },
};

function bubbleClass(option: string, row: OpticalRow): string {
  const isKey = row.correct.includes(option);
  const isMarked = row.marked === option;
  if (isMarked && row.status === 'correct') return 'bg-emerald-600 border-emerald-700 text-white ring-2 ring-emerald-600 ring-offset-1';
  if (isMarked && row.status === 'wrong') return 'bg-red-600 border-red-700 text-white';
  if (isMarked) return 'bg-gray-500 border-gray-600 text-white';
  if (isKey) return 'bg-white border-emerald-600 border-[3px] text-emerald-800 font-bold';
  return 'bg-white border-gray-300 text-gray-400';
}

function rowClass(status: OpticalRowStatus): string {
  switch (status) {
    case 'empty':
      return 'bg-gray-100';
    case 'multi':
      return 'bg-amber-50';
    case 'cancelled':
      return 'opacity-60';
    default:
      return '';
  }
}

const Row: React.FC<{ row: OpticalRow }> = ({ row }) => {
  const mark = STATUS_MARK[row.status];
  const description =
    `Soru ${row.questionNumber}: ${mark.label}` +
    (row.marked ? `, işaretlenen ${row.marked}` : '') +
    (row.correct.length > 0 ? `, doğru cevap ${row.correct.join(', ')}` : '');
  return (
    <li
      className={`flex items-center gap-1.5 px-1.5 py-0.5 rounded ${rowClass(row.status)}`}
      aria-label={description}
      data-status={row.status}
      data-question={row.questionNumber}
      style={exactColors}
    >
      <span className="w-6 text-right text-[10px] font-bold text-gray-700 tabular-nums">{row.questionNumber}</span>
      {OPTICAL_OPTIONS.map((o) => (
        <span
          key={o}
          aria-hidden="true"
          data-option={o}
          data-key={row.correct.includes(o) || undefined}
          data-marked={row.marked === o || undefined}
          className={`w-[18px] h-[18px] rounded-full border flex items-center justify-center text-[9px] leading-none ${bubbleClass(o, row)}`}
          style={exactColors}
        >
          {o}
        </span>
      ))}
      <span aria-hidden="true" className={`w-4 text-center text-[11px] font-bold ${mark.className}`} title={mark.label}>
        {mark.symbol}
      </span>
    </li>
  );
};

/**
 * Optical form of one student: every test question with the bubble the student marked and the correct answer
 * of the student's booklet. Colours are backed by symbols so a black-and-white copy stays readable.
 */
export const OpticalAnswerSheet: React.FC<OpticalAnswerSheetProps> = ({ rows, bookletType }) => {
  const columns: OpticalRow[][] = [];
  for (let i = 0; i < rows.length; i += ROWS_PER_COLUMN) columns.push(rows.slice(i, i + ROWS_PER_COLUMN));
  const count = (s: OpticalRowStatus) => rows.filter((r) => r.status === s).length;

  return (
    <div className="space-y-3" data-testid="optical-sheet">
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-[11px] text-gray-700">
        <span>
          Kitapçık türü: <strong>{bookletType?.trim() || 'A'}</strong>
          {bookletType ? '' : ' (tek kitapçık)'}
        </span>
        <span>Doğru: <strong>{count('correct')}</strong></span>
        <span>Yanlış: <strong>{count('wrong')}</strong></span>
        <span>Boş: <strong>{count('empty')}</strong></span>
        {count('multi') > 0 && <span>Çift işaret: <strong>{count('multi')}</strong></span>}
        {count('cancelled') > 0 && <span>İptal: <strong>{count('cancelled')}</strong></span>}
      </div>
      <div className="flex flex-wrap gap-4 border border-gray-300 rounded-lg p-3 break-inside-avoid" style={{ breakInside: 'avoid' }}>
        {columns.map((col, i) => (
          <ol key={i} className="space-y-0.5" aria-label={`Sorular ${col[0].questionNumber}–${col[col.length - 1].questionNumber}`}>
            {col.map((r) => (
              <Row key={r.questionNumber} row={r} />
            ))}
          </ol>
        ))}
      </div>
      <ul className="flex flex-wrap gap-x-4 gap-y-1 text-[10px] text-gray-600" aria-label="Optik form açıklaması">
        <li className="flex items-center gap-1">
          <span className="w-3.5 h-3.5 rounded-full border-[3px] border-emerald-600 bg-white" style={exactColors} /> Doğru cevap (yeşil çerçeve)
        </li>
        <li className="flex items-center gap-1">
          <span className="w-3.5 h-3.5 rounded-full bg-emerald-600 ring-2 ring-emerald-600 ring-offset-1" style={exactColors} /> Öğrencinin doğru işareti (✓)
        </li>
        <li className="flex items-center gap-1">
          <span className="w-3.5 h-3.5 rounded-full bg-red-600" style={exactColors} /> Öğrencinin yanlış işareti (✗)
        </li>
        <li className="flex items-center gap-1">
          <span className="w-6 h-3.5 rounded bg-gray-100 border border-gray-300" style={exactColors} /> Boş bırakılan soru (B)
        </li>
        <li>Ç: çift / okunamayan işaret · İ: iptal edilen soru</li>
      </ul>
    </div>
  );
};
