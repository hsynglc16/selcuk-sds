import type { TermSetupCourseDto } from '../types';

export interface TermSetupGroup {
  key: string;
  label: string;
  courses: TermSetupCourseDto[];
}

/** Groups by yarıyıl ("1. Sınıf – 1. Yarıyıl"); courses without a semester go to "Seçmeli havuz" at the end. */
export function groupTermSetupCourses(courses: TermSetupCourseDto[]): TermSetupGroup[] {
  const groups = new Map<string, TermSetupGroup>();
  const sorted = [...courses].sort((a, b) => (a.semester ?? 99) - (b.semester ?? 99));
  for (const course of sorted) {
    const key = course.semester ? `s${course.semester}` : 'pool';
    const label = course.semester
      ? `${course.classYear ?? Math.ceil(course.semester / 2)}. Sınıf – ${course.semester}. Yarıyıl`
      : 'Seçmeli havuz';
    if (!groups.has(key)) groups.set(key, { key, label, courses: [] });
    groups.get(key)!.courses.push(course);
  }
  return [...groups.values()];
}

/** Ids that start checked: everything not already opened this term. */
export function initialSelection(courses: TermSetupCourseDto[]): Set<string> {
  return new Set(courses.filter((c) => !c.alreadyOffered).map((c) => c.bolognaCourseId));
}

/** Runs `fn` over `ids` in sequential chunks, reporting how many ids are done after each chunk. */
export async function runInChunks<T>(
  ids: string[],
  size: number,
  fn: (chunk: string[]) => Promise<T[]>,
  onProgress: (done: number) => void
): Promise<{ results: T[]; failedChunks: { ids: string[]; error: unknown }[] }> {
  const results: T[] = [];
  const failedChunks: { ids: string[]; error: unknown }[] = [];
  for (let i = 0; i < ids.length; i += size) {
    const chunk = ids.slice(i, i + size);
    try {
      results.push(...(await fn(chunk)));
    } catch (error) {
      failedChunks.push({ ids: chunk, error });
    }
    onProgress(Math.min(i + size, ids.length));
  }
  return { results, failedChunks };
}
