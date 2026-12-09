import React from 'react';
import { COURSE_KIND_CLASSES, COURSE_KIND_LABELS, courseKind } from '../../lib/bologna';
import type { CourseType } from '../../types';

/** "Zorunlu" / "Seçmeli" / "Ortak zorunlu" badge for a Bologna course. */
export const CourseTypeBadge: React.FC<{ name?: string | null; type?: CourseType | null }> = ({ name, type }) => {
  const kind = courseKind(name, type);
  return (
    <span
      className={`inline-block whitespace-nowrap px-2 py-0.5 rounded-full border text-[11px] font-semibold ${COURSE_KIND_CLASSES[kind]}`}
    >
      {COURSE_KIND_LABELS[kind]}
    </span>
  );
};
