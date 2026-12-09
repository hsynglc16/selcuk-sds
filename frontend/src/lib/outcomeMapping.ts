import type { LearningOutcomeDto } from '../types';

/** Exam step 5 state: outcome id → mapped question numbers (sorted). */
export type MappingState = Record<number, number[]>;

export function toMappingState(outcomes: LearningOutcomeDto[]): MappingState {
  return Object.fromEntries(outcomes.map((o) => [o.id, [...o.mappedQuestionNumbers].sort((a, b) => a - b)]));
}

export function toggleQuestion(state: MappingState, outcomeId: number, questionNo: number): MappingState {
  const current = state[outcomeId] ?? [];
  const next = current.includes(questionNo)
    ? current.filter((q) => q !== questionNo)
    : [...current, questionNo].sort((a, b) => a - b);
  return { ...state, [outcomeId]: next };
}

export function clampMappings(state: MappingState, questionCount: number): MappingState {
  return Object.fromEntries(
    Object.entries(state).map(([id, qs]) => [Number(id), qs.filter((q) => q >= 1 && q <= questionCount)])
  );
}

/**
 * Merges server outcomes into local state: edits for ids still present are kept,
 * new ids start from the server mapping, ids no longer present are dropped.
 */
export function mergeMappingState(prev: MappingState, outcomes: LearningOutcomeDto[]): MappingState {
  return Object.fromEntries(
    outcomes.map((o) => [
      o.id,
      prev[o.id] !== undefined ? prev[o.id] : [...o.mappedQuestionNumbers].sort((a, b) => a - b),
    ])
  );
}

export type OutcomeRelation = 'Primary' | 'Secondary';

/** Explicit relation/share per outcome and question; absent = equal split of the question's points. */
export type LinkState = Record<number, Record<number, { relation: OutcomeRelation; share: number }>>;

export interface QuestionLinkPayload {
  questionNumber: number;
  relation: OutcomeRelation;
  share: number;
}

/** Explicit (non-default) links saved on the server. */
export function toLinkState(outcomes: LearningOutcomeDto[]): LinkState {
  return Object.fromEntries(
    outcomes.map((o) => [
      o.id,
      Object.fromEntries(
        (o.questionLinks ?? [])
          .filter((l) => !l.isDefaultShare)
          .map((l) => [l.questionNumber, { relation: l.relation, share: l.share }])
      ),
    ])
  );
}

/** Sum of explicit shares per question over all outcomes that measure it (no double counting if ≤ 100). */
export function shareTotals(state: MappingState, links: LinkState): Record<number, number> {
  const totals: Record<number, number> = {};
  for (const [id, qs] of Object.entries(state)) {
    for (const q of qs) {
      const link = links[Number(id)]?.[q];
      if (link) totals[q] = (totals[q] ?? 0) + link.share;
    }
  }
  return totals;
}

/**
 * Builds the complete-exam payload: one entry per outcome in outcome order,
 * question numbers limited to 1..questionCount, deduplicated and sorted; explicit links only for mapped questions.
 */
export function buildMappingPayload(
  outcomes: LearningOutcomeDto[],
  state: MappingState,
  questionCount: number,
  links: LinkState = {}
): { learningOutcomeId: number; mappedQuestionNumbers: number[]; questionLinks?: QuestionLinkPayload[] }[] {
  return outcomes.map((o) => {
    const mapped = [...new Set(state[o.id] ?? [])].filter((q) => q >= 1 && q <= questionCount).sort((a, b) => a - b);
    const questionLinks = mapped
      .filter((q) => links[o.id]?.[q])
      .map((q) => ({ questionNumber: q, relation: links[o.id][q].relation, share: links[o.id][q].share }));
    return questionLinks.length > 0
      ? { learningOutcomeId: o.id, mappedQuestionNumbers: mapped, questionLinks }
      : { learningOutcomeId: o.id, mappedQuestionNumbers: mapped };
  });
}

export function toMappingPayload(state: MappingState): { learningOutcomeId: number; mappedQuestionNumbers: number[] }[] {
  return Object.entries(state).map(([id, qs]) => ({ learningOutcomeId: Number(id), mappedQuestionNumbers: qs }));
}
