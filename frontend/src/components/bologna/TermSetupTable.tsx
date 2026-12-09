import React from 'react';
import { CourseTypeBadge } from './CourseTypeBadge';
import { thClass, tdClass } from '../PanelShell';
import { groupTermSetupCourses } from '../../lib/termSetup';
import type { TermSetupCourseDto } from '../../types';

interface TermSetupTableProps {
  courses: TermSetupCourseDto[];
  selected: Set<string>;
  disabled?: boolean;
  onChange: (next: Set<string>) => void;
}

/** Term courses grouped by sınıf / yarıyıl with a checkbox per course and a select-all per group. */
export const TermSetupTable: React.FC<TermSetupTableProps> = ({ courses, selected, disabled, onChange }) => {
  const groups = groupTermSetupCourses(courses);

  const toggle = (id: string) => {
    const next = new Set(selected);
    if (next.has(id)) next.delete(id);
    else next.add(id);
    onChange(next);
  };

  const setGroup = (ids: string[], checked: boolean) => {
    const next = new Set(selected);
    ids.forEach((id) => (checked ? next.add(id) : next.delete(id)));
    onChange(next);
  };

  return (
    <div className="space-y-5">
      {groups.map((group) => {
        const selectable = group.courses.filter((c) => !c.alreadyOffered).map((c) => c.bolognaCourseId);
        const allChecked = selectable.length > 0 && selectable.every((id) => selected.has(id));
        return (
          <section key={group.key} aria-label={group.label} className="rounded-2xl border border-gray-100 bg-white overflow-x-auto">
            <div className="flex items-center justify-between gap-3 bg-gray-50/80 px-4 py-2.5 border-b border-gray-100">
              <h3 className="text-sm font-bold text-gray-900">{group.label}</h3>
              <button
                type="button"
                disabled={disabled || selectable.length === 0}
                onClick={() => setGroup(selectable, !allChecked)}
                className="text-[11px] font-semibold text-blue-700 hover:underline disabled:opacity-50"
              >
                {allChecked ? 'Tümünü kaldır' : 'Tümünü seç'}
              </button>
            </div>
            <table className="w-full">
              <thead className="border-b border-gray-100">
                <tr>
                  <th className={thClass}>
                    <span className="sr-only">Seç</span>
                  </th>
                  <th className={thClass}>Kod</th>
                  <th className={thClass}>Ders</th>
                  <th className={thClass}>Tür</th>
                  <th className={thClass}>AKTS</th>
                  <th className={thClass}>Öğretim elemanı</th>
                  <th className={thClass}>Durum</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-gray-100">
                {group.courses.map((c) => (
                  <tr key={c.bolognaCourseId} className={c.alreadyOffered ? 'opacity-60' : undefined}>
                    <td className={tdClass}>
                      <input
                        type="checkbox"
                        aria-label={`${c.code} ${c.name}`}
                        checked={!c.alreadyOffered && selected.has(c.bolognaCourseId)}
                        disabled={disabled || c.alreadyOffered}
                        onChange={() => toggle(c.bolognaCourseId)}
                        className="h-4 w-4 accent-[#E0B10F]"
                      />
                    </td>
                    <td className={`${tdClass} font-semibold whitespace-nowrap`}>{c.code}</td>
                    <td className={tdClass}>{c.name}</td>
                    <td className={tdClass}>
                      <CourseTypeBadge name={c.name} type={c.courseType} />
                    </td>
                    <td className={tdClass}>{c.ects ?? '—'}</td>
                    <td className={tdClass}>
                      {c.matchedUserFullName ? (
                        c.matchedUserFullName
                      ) : c.instructorName ? (
                        <span className="inline-flex rounded-full bg-amber-100 px-2 py-0.5 text-[11px] font-semibold text-amber-900">
                          Yeni hesap: {c.instructorName}
                        </span>
                      ) : (
                        <span className="text-gray-500">Koordinatör yok</span>
                      )}
                    </td>
                    <td className={tdClass}>
                      {c.alreadyOffered ? (
                        <span className="text-gray-600 font-medium">Zaten açık</span>
                      ) : c.existsInCatalog ? (
                        <span className="text-emerald-700 font-medium">Katalogda</span>
                      ) : (
                        <span className="text-blue-700 font-medium">Yeni</span>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </section>
        );
      })}
    </div>
  );
};
