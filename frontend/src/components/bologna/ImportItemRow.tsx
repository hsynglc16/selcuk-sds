import React, { useState } from 'react';
import { AlertTriangle, ChevronDown, ChevronUp } from 'lucide-react';
import { tdClass } from '../PanelShell';
import { COURSE_TYPE_LABELS, diffOutcomes, fieldChanges, isDecidable } from '../../lib/bologna';
import type { BolognaImportItemDto } from '../../types';

interface Props {
  item: BolognaImportItemDto;
  checked: boolean;
  onToggle: () => void;
}

/** One comparison row: decision checkbox, field diff (old struck out, new highlighted), outcome diff on expand. */
export const ImportItemRow: React.FC<Props> = ({ item, checked, onToggle }) => {
  const [open, setOpen] = useState(false);
  const changes = fieldChanges(item.current, item.incoming);
  const showsOutcomes = item.outcomesChanged || (item.changeKind === 'New' && item.incomingOutcomes.length > 0);
  const f = item.incoming;
  const notice = item.error ?? item.warning;
  const noticeId = `item-${item.id}-notice`;
  const outcomesId = `outcomes-${item.id}`;

  return (
    <>
      <tr className={item.isBlocked ? 'bg-red-50/40' : undefined}>
        <td className={tdClass}>
          {item.changeKind !== 'Unchanged' && (
            <input
              type="checkbox"
              aria-label={`${f.courseCode} onayla`}
              checked={checked}
              disabled={!isDecidable(item)}
              aria-describedby={notice ? noticeId : undefined}
              onChange={onToggle}
            />
          )}
        </td>
        <td className={`${tdClass} font-semibold`}>{f.courseCode}</td>
        <td className={tdClass}>
          <div>{f.courseName}</div>
          <div className="text-[11px] text-gray-500">
            {f.semester ?? '—'}. yarıyıl · {f.ects ?? '—'} AKTS · {f.courseType ? COURSE_TYPE_LABELS[f.courseType] : '—'} · T/U{' '}
            {f.theoryHours ?? '—'}/{f.practiceHours ?? '—'}
          </div>
          {notice && (
            <div id={noticeId} className="mt-1 flex items-center gap-1 text-[11px] text-amber-700">
              <AlertTriangle className="w-3.5 h-3.5" aria-hidden="true" />
              {notice}
            </div>
          )}
        </td>
        <td className={tdClass}>
          {changes.length === 0 ? (
            <span className="text-gray-400">—</span>
          ) : (
            <ul className="space-y-0.5">
              {changes.map((c) => (
                <li key={c.key}>
                  <span className="text-gray-500">{c.label}: </span>
                  <span className="sr-only">eski: </span>
                  <del className="text-red-600">{c.from}</del> <span aria-hidden="true">→</span>{' '}
                  <span className="sr-only">yeni: </span>
                  <ins className="no-underline font-semibold text-emerald-700">{c.to}</ins>
                </li>
              ))}
            </ul>
          )}
        </td>
        <td className={tdClass}>
          {showsOutcomes && (
            <button
              type="button"
              onClick={() => setOpen((v) => !v)}
              aria-expanded={open}
              aria-controls={outcomesId}
              className="inline-flex items-center gap-1 text-xs font-semibold text-gray-700 hover:text-gray-900"
            >
              {open ? <ChevronUp className="w-3.5 h-3.5" aria-hidden="true" /> : <ChevronDown className="w-3.5 h-3.5" aria-hidden="true" />}
              Çıktı farkı
            </button>
          )}
        </td>
      </tr>
      {open && (
        <tr>
          <td />
          <td id={outcomesId} className={tdClass} colSpan={4}>
            <div className="text-[11px] text-gray-500 mb-1">
              {item.currentOutcomeVersionNo ? `Mevcut: v${item.currentOutcomeVersionNo}` : 'Mevcut sürüm yok'} → yeni sürüm
            </div>
            <ul className="space-y-1">
              {diffOutcomes(item.currentOutcomes, item.incomingOutcomes).map((row, i) => (
                <li
                  key={i}
                  data-status={row.status}
                  className={
                    row.status === 'added'
                      ? 'rounded bg-emerald-50 px-2 py-1 text-emerald-800'
                      : row.status === 'removed'
                      ? 'rounded bg-red-50 px-2 py-1 text-red-700 line-through'
                      : 'px-2 py-1 text-gray-700'
                  }
                >
                  <span aria-hidden="true">{row.status === 'added' ? '+ ' : row.status === 'removed' ? '− ' : ''}</span>
                  {row.status !== 'kept' && <span className="sr-only">{row.status === 'added' ? 'Eklendi: ' : 'Kaldırıldı: '}</span>}
                  <span>{row.text}</span>
                </li>
              ))}
            </ul>
          </td>
        </tr>
      )}
    </>
  );
};
