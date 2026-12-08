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

/**
 * Builds the complete-exam payload: one entry per outcome in outcome order,
 * question numbers limited to 1..questionCount, deduplicated and sorted.
 */
export function buildMappingPayload(
  outcomes: LearningOutcomeDto[],
  state: MappingState,
  questionCount: number
): { learningOutcomeId: number; mappedQuestionNumbers: number[] }[] {
  return outcomes.map((o) => ({
    learningOutcomeId: o.id,
    mappedQuestionNumbers: [...new Set(state[o.id] ?? [])]
      .filter((q) => q >= 1 && q <= questionCount)
      .sort((a, b) => a - b),
  }));
}

export function toMappingPayload(state: MappingState): { learningOutcomeId: number; mappedQuestionNumbers: number[] }[] {
  return Object.entries(state).map(([id, qs]) => ({ learningOutcomeId: Number(id), mappedQuestionNumbers: qs }));
}
