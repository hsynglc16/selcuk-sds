import type { EvaluationType, StudentQuestionAnswerDto } from '../types';

export const OPTICAL_OPTIONS = ['A', 'B', 'C', 'D', 'E'] as const;

export type OpticalRowStatus = 'correct' | 'wrong' | 'empty' | 'multi' | 'cancelled';

export interface OpticalRow {
  questionNumber: number;
  /** The single option the student marked; null for blank or multiple/unreadable marks. */
  marked: string | null;
  /** Correct options of the student's own booklet key (several when the exam allows it). */
  correct: string[];
  status: OpticalRowStatus;
}

const isOption = (s: string) => /^[A-E]$/.test(s);

/** Classic (open-ended) questions of a Mixed exam are scored by hand and have no place on the optical form. */
function isOpenEnded(a: StudentQuestionAnswerDto): boolean {
  return a.isOpenEnded === true || a.correctOptions === 'Klasik';
}

/**
 * Rows of the optical form for one student. The answers already come in the student's own booklet numbering
 * with that booklet's answer key, so no remapping is done here.
 */
export function buildOpticalRows(answers: StudentQuestionAnswerDto[]): OpticalRow[] {
  return answers
    .filter((a) => !isOpenEnded(a))
    .map((a) => {
      const status: OpticalRowStatus = a.isCancelled
        ? 'cancelled'
        : a.isMultiMark
        ? 'multi'
        : a.isEmpty
        ? 'empty'
        : a.isCorrect
        ? 'correct'
        : 'wrong';
      const given = (a.givenAnswer ?? '').trim().toUpperCase();
      return {
        questionNumber: a.questionNumber,
        marked: status !== 'multi' && status !== 'empty' && isOption(given) ? given : null,
        correct: a.isCancelled
          ? []
          : (a.correctOptions ?? '')
              .split(',')
              .map((o) => o.trim().toUpperCase())
              .filter(isOption),
        status,
      };
    });
}

/** Optical form is shown for test exams and for the test part of Mixed exams. */
export function hasOpticalForm(evaluationType: EvaluationType | undefined, answers: StudentQuestionAnswerDto[]): boolean {
  return evaluationType !== 'OpenEnded' && buildOpticalRows(answers).length > 0;
}
