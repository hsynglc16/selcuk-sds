import type {
  BolognaImportItemDto,
  BolognaImportSummaryDto,
  CourseFieldsDto,
  CourseType,
  ImportChangeKind,
  OutcomeSetSource,
} from '../types';

export const CHANGE_KIND_LABELS: Record<ImportChangeKind, string> = {
  New: 'Yeni',
  Changed: 'Değişen',
  Removed: 'Kaldırılan',
  Unchanged: 'Değişmeyen',
};

export const COURSE_TYPE_LABELS: Record<CourseType, string> = {
  Compulsory: 'Z',
  Elective: 'S',
};

export type CourseKind = 'Common' | 'Compulsory' | 'Elective' | 'Unknown';

/**
 * YÖK common compulsory courses (ortak zorunlu: Türk Dili, Atatürk İlkeleri ve İnkılap Tarihi, Yabancı Dil).
 * Bologna lists them as "Normal Ders (Zorunlu)" without a separate marker, so they are recognised by name.
 */
const COMMON_COURSE_PATTERN = /T[ÜU]RK D[İI]L[İI]|ATAT[ÜU]RK [İI]LKELER[İI]|YABANCI D[İI]L/;

export function courseKind(name: string | null | undefined, type: CourseType | null | undefined): CourseKind {
  if (type === 'Elective') return 'Elective';
  if (type === 'Compulsory') {
    return COMMON_COURSE_PATTERN.test((name ?? '').toLocaleUpperCase('tr-TR')) ? 'Common' : 'Compulsory';
  }
  return 'Unknown';
}

export const COURSE_KIND_LABELS: Record<CourseKind, string> = {
  Common: 'Ortak zorunlu',
  Compulsory: 'Zorunlu',
  Elective: 'Seçmeli',
  Unknown: '—',
};

export const COURSE_KIND_CLASSES: Record<CourseKind, string> = {
  Common: 'bg-sky-50 text-sky-800 border-sky-200',
  Compulsory: 'bg-gray-900 text-white border-gray-900',
  Elective: 'bg-amber-50 text-amber-800 border-amber-200',
  Unknown: 'bg-white text-gray-400 border-gray-200',
};

export const OUTCOME_SOURCE_LABELS: Record<OutcomeSetSource, string> = {
  Bologna: 'Bologna',
  Manual: 'Elle',
};

export function outcomeVersionLabel(versionNo?: number | null, source?: OutcomeSetSource | null): string {
  if (!versionNo) return '—';
  return source ? `v${versionNo} · ${OUTCOME_SOURCE_LABELS[source]}` : `v${versionNo}`;
}

/** Same normalization as backend `BolognaDiff`: trim, collapse whitespace, tr-TR lower case. */
export function normalizeText(text: string): string {
  return text.trim().replace(/\s+/g, ' ').toLocaleLowerCase('tr-TR');
}

export interface OutcomeDiffRow {
  text: string;
  status: 'kept' | 'added' | 'removed';
}

/** Order-aware diff (LCS on normalized text). A reordered list shows removed + added rows. */
export function diffOutcomes(current: string[], incoming: string[]): OutcomeDiffRow[] {
  const a = current.map(normalizeText);
  const b = incoming.map(normalizeText);
  const lcs: number[][] = Array.from({ length: a.length + 1 }, () => new Array<number>(b.length + 1).fill(0));
  for (let i = a.length - 1; i >= 0; i--) {
    for (let j = b.length - 1; j >= 0; j--) {
      lcs[i][j] = a[i] === b[j] ? lcs[i + 1][j + 1] + 1 : Math.max(lcs[i + 1][j], lcs[i][j + 1]);
    }
  }
  const rows: OutcomeDiffRow[] = [];
  let i = 0;
  let j = 0;
  while (i < a.length && j < b.length) {
    if (a[i] === b[j]) {
      rows.push({ text: incoming[j], status: 'kept' });
      i++;
      j++;
    } else if (lcs[i + 1][j] >= lcs[i][j + 1]) {
      rows.push({ text: current[i++], status: 'removed' });
    } else {
      rows.push({ text: incoming[j++], status: 'added' });
    }
  }
  while (i < a.length) rows.push({ text: current[i++], status: 'removed' });
  while (j < b.length) rows.push({ text: incoming[j++], status: 'added' });
  return rows;
}

export interface FieldChange {
  key: 'courseName' | 'semester' | 'ects' | 'courseType' | 'hours' | 'catalog';
  label: string;
  from: string;
  to: string;
}

const show = (v: string | number | null | undefined) => (v === null || v === undefined || v === '' ? '—' : String(v));

/** Field-level differences between the catalog course and the Bologna row. Empty for new courses. */
export function fieldChanges(current: CourseFieldsDto | null | undefined, incoming: CourseFieldsDto): FieldChange[] {
  if (!current) return [];
  const type = (t?: CourseType | null) => (t ? COURSE_TYPE_LABELS[t] : '—');
  const hours = (theory?: number | null, practice?: number | null) => `${show(theory)} / ${show(practice)}`;
  // Mirror backend BolognaDiff.Classify: null incoming hours mean "unknown", never a change.
  const incomingTheory = incoming.theoryHours ?? current.theoryHours;
  const incomingPractice = incoming.practiceHours ?? current.practiceHours;
  const candidates: FieldChange[] = [
    { key: 'courseName', label: 'Ders adı', from: current.courseName, to: incoming.courseName },
    { key: 'semester', label: 'Yarıyıl', from: show(current.semester), to: show(incoming.semester) },
    { key: 'ects', label: 'AKTS', from: show(current.ects), to: show(incoming.ects) },
    { key: 'courseType', label: 'Z/S', from: type(current.courseType), to: type(incoming.courseType) },
    { key: 'hours', label: 'T/U saati', from: hours(current.theoryHours, current.practiceHours), to: hours(incomingTheory, incomingPractice) },
    {
      key: 'catalog',
      label: 'Katalog',
      from: current.isActiveInCatalog ? 'Aktif' : 'Katalogda yok',
      to: incoming.isActiveInCatalog ? 'Aktif' : 'Katalogda yok',
    },
  ];
  return candidates.filter((c) =>
    c.key === 'courseName' ? normalizeText(c.from) !== normalizeText(c.to) : c.from !== c.to
  );
}

export type FetchAction = 'fetch' | 'retry' | 'ready' | 'closed';

/** What the import page does next, from the latest batch summary. */
export function nextFetchAction(summary: BolognaImportSummaryDto): FetchAction {
  if (summary.status === 'Ready') return 'ready';
  if (summary.status !== 'Fetching') return 'closed';
  if (summary.pendingDetails > 0) return 'fetch';
  return summary.failedDetails > 0 ? 'retry' : 'fetch';
}

export function fetchProgress(summary: BolognaImportSummaryDto): { done: number; total: number } {
  return { done: summary.totalItems - summary.pendingDetails - summary.failedDetails, total: summary.totalItems };
}

/** Rows the user can approve or reject. */
export function isDecidable(item: BolognaImportItemDto): boolean {
  return item.changeKind !== 'Unchanged' && !item.isBlocked;
}

export const DEFAULT_BOLOGNA_BASE_URL = 'https://bolognayeni.selcuk.edu.tr';

const escapeRegExp = (text: string) => text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');

/** "https://host/path/" → "host/path" (scheme, "www." and trailing slashes dropped) for matching pasted addresses. */
function hostAndPath(baseUrl: string): string {
  return baseUrl.trim().replace(/^[a-z]+:\/\//i, '').replace(/^www\./i, '').replace(/\/+$/, '');
}

/**
 * Accepts a program id or a pasted course-plan address on the configured Bologna site
 * (e.g. https://bolognayeni.selcuk.edu.tr/teknoloji_fakultesi-bilgisayar_muhendisligi/dersler) and returns the id.
 * The site address comes from System Admin settings, so a new Bologna address needs no code change here.
 */
export function bolognaProgramIdFromInput(value: string, baseUrl: string = DEFAULT_BOLOGNA_BASE_URL): string {
  const site = hostAndPath(baseUrl || DEFAULT_BOLOGNA_BASE_URL);
  const pattern = new RegExp(`^\\s*(?:[a-z]+:\\/\\/)?(?:www\\.)?${escapeRegExp(site)}\\/([^/?#\\s]+)`, 'i');
  const fromUrl = value.match(pattern);
  return (fromUrl ? fromUrl[1] : value).toLowerCase();
}
