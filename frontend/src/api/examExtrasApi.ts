// Exam endpoints added for the yönerge gaps (suspicious-match approval, score history, question scores, ...).
import { apiClient } from './client';
import type { ExamStudentDto, MatchingSummaryResponse, ScoresOverviewResponse } from '../types';

export interface ScoreChangeDto {
  id: number;
  examStudentId: number;
  studentNumber: string;
  changeGroupId: string;
  field: string;
  fieldLabel: string;
  oldValue?: number | null;
  newValue?: number | null;
  reason: string;
  changedBy?: string | null;
  changedAt: string;
  isRevert: boolean;
}

export const examExtrasApi = {
  confirmMatches: async (
    examId: number,
    payload: { approveIds?: number[]; rejectIds?: number[]; approveAll?: boolean }
  ): Promise<MatchingSummaryResponse> => {
    const { data } = await apiClient.post<MatchingSummaryResponse>(`/exams/${examId}/match/confirm`, payload);
    return data;
  },

  getScoreChanges: async (examId: number, studentId?: number): Promise<ScoreChangeDto[]> => {
    const { data } = await apiClient.get<ScoreChangeDto[]>(`/exams/${examId}/score-changes`, {
      params: studentId ? { studentId } : undefined,
    });
    return data;
  },

  revertLastScoreChange: async (examId: number, studentId: number, reason: string): Promise<ExamStudentDto> => {
    const { data } = await apiClient.post<ExamStudentDto>(
      `/exams/${examId}/students/${studentId}/score-changes/revert`,
      { reason }
    );
    return data;
  },

  applyBonus: async (
    examId: number,
    payload: { bonusScore: number; additive?: boolean; studentIds?: number[] | null; reason: string }
  ): Promise<ScoresOverviewResponse> => {
    const { data } = await apiClient.post<ScoresOverviewResponse>(`/exams/${examId}/bonus`, payload);
    return data;
  },
};
