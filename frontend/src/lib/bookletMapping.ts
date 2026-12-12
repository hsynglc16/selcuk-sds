import type { ParsedQuestionDto } from '../api/ai';

export const OPTION_LETTERS = ['A', 'B', 'C', 'D', 'E'] as const;
export const IDENTITY_MAP = 'ABCDE';

export interface BookletRow {
  bookletType: string;
  questionNumber: number;
  canonicalQuestionNumber: number;
  optionMap: string;
}

/** Normalizes text for comparison: lower-case (tr), letters/digits only, single spaces. */
export function normalizeText(text: string | null | undefined): string {
  return (text ?? '')
    .toLocaleLowerCase('tr-TR')
    .replace(/[^\p{L}\p{N}]+/gu, ' ')
    .trim();
}

/** Token-set Jaccard similarity in [0, 1]. */
export function similarity(a: string | null | undefined, b: string | null | undefined): number {
  const ta = new Set(normalizeText(a).split(' ').filter(Boolean));
  const tb = new Set(normalizeText(b).split(' ').filter(Boolean));
  if (ta.size === 0 || tb.size === 0) return 0;
  let inter = 0;
  ta.forEach((t) => {
    if (tb.has(t)) inter++;
  });
  return inter / (ta.size + tb.size - inter);
}

function optionTexts(q: ParsedQuestionDto): (string | null | undefined)[] {
  return [q.options.a, q.options.b, q.options.c, q.options.d, q.options.e];
}

export interface MappingSuggestion {
  rows: BookletRow[];
  /** Questions of the other booklet whose match is uncertain (low similarity) and need a manual check. */
  uncertain: number[];
}

/**
 * Suggests, for each question of `other`, its counterpart in booklet A and the option permutation, by comparing the
 * question and option texts that the AI extracted from both booklet files. Greedy best-first assignment keeps the
 * mapping one-to-one. The instructor reviews and confirms the result; nothing is saved here.
 */
export function suggestMapping(
  bookletType: string,
  questionCount: number,
  bookletA: ParsedQuestionDto[],
  other: ParsedQuestionDto[],
): MappingSuggestion {
  const pairs: { o: number; a: number; score: number }[] = [];
  for (const oq of other) {
    for (const aq of bookletA) {
      const optScore =
        optionTexts(oq).reduce((s, ot) => s + Math.max(...optionTexts(aq).map((at) => similarity(ot, at))), 0) / 5;
      pairs.push({ o: oq.number, a: aq.number, score: 0.7 * similarity(oq.text, aq.text) + 0.3 * optScore });
    }
  }
  pairs.sort((x, y) => y.score - x.score);
  const usedO = new Set<number>();
  const usedA = new Set<number>();
  const chosen = new Map<number, { a: number; score: number }>();
  for (const p of pairs) {
    if (usedO.has(p.o) || usedA.has(p.a)) continue;
    usedO.add(p.o);
    usedA.add(p.a);
    chosen.set(p.o, { a: p.a, score: p.score });
  }

  const uncertain: number[] = [];
  const rows: BookletRow[] = [];
  for (let qNo = 1; qNo <= questionCount; qNo++) {
    const match = chosen.get(qNo);
    const oq = other.find((q) => q.number === qNo);
    const aq = match ? bookletA.find((q) => q.number === match.a) : undefined;
    if (!match || match.score < 0.5) uncertain.push(qNo);
    rows.push({
      bookletType,
      questionNumber: qNo,
      canonicalQuestionNumber: match?.a ?? qNo,
      optionMap: oq && aq ? optionPermutation(oq, aq) : IDENTITY_MAP,
    });
  }
  return { rows, uncertain };
}

/** For each option of `oq` (A..E), the letter of the most similar option in `aq`; falls back to identity if not a permutation. */
export function optionPermutation(oq: ParsedQuestionDto, aq: ParsedQuestionDto): string {
  const o = optionTexts(oq);
  const a = optionTexts(aq);
  const used = new Set<number>();
  const result: string[] = [];
  const candidates = o
    .flatMap((ot, i) => a.map((at, j) => ({ i, j, s: similarity(ot, at) })))
    .sort((x, y) => y.s - x.s);
  const assigned = new Map<number, number>();
  for (const c of candidates) {
    if (assigned.has(c.i) || used.has(c.j) || c.s === 0) continue;
    assigned.set(c.i, c.j);
    used.add(c.j);
  }
  for (let i = 0; i < 5; i++) {
    const j = assigned.get(i);
    result.push(j === undefined ? '' : OPTION_LETTERS[j]);
  }
  // Fill unknown slots with the remaining letters in order, keeping a valid permutation.
  const remaining = OPTION_LETTERS.filter((l) => !result.includes(l));
  const filled = result.map((r) => (r === '' ? remaining.shift()! : r)).join('');
  return isPermutation(filled) ? filled : IDENTITY_MAP;
}

export function isPermutation(map: string): boolean {
  const m = map.toUpperCase();
  return m.length === 5 && new Set(m).size === 5 && [...m].every((c) => (OPTION_LETTERS as readonly string[]).includes(c));
}

/** Client-side mirror of the server validation. */
export function validateMapping(rows: BookletRow[], questionCount: number): string[] {
  const errors: string[] = [];
  const byBooklet = new Map<string, BookletRow[]>();
  rows.forEach((r) => byBooklet.set(r.bookletType, [...(byBooklet.get(r.bookletType) ?? []), r]));
  byBooklet.forEach((list, b) => {
    const counts = new Map<number, number>();
    list.forEach((r) => counts.set(r.canonicalQuestionNumber, (counts.get(r.canonicalQuestionNumber) ?? 0) + 1));
    counts.forEach((n, c) => {
      if (n > 1) errors.push(`${b} kitapçığında A kitapçığının ${c}. sorusu birden fazla soruya eşlenmiş.`);
      if (c < 1 || c > questionCount) errors.push(`${b} kitapçığında A karşılığı 1–${questionCount} arasında olmalıdır.`);
    });
    list.forEach((r) => {
      if (!isPermutation(r.optionMap)) errors.push(`${b} kitapçığı ${r.questionNumber}. soru: seçenek eşlemesi geçersiz.`);
    });
  });
  return errors;
}
