import { apiClient } from './client';

export type ImprovementActionStatus = 'Planned' | 'Applied' | 'Evaluated';

export interface OutcomeRateDto {
  code: string;
  description: string;
  successRate?: number | null;
  measured: boolean;
}

export interface ImprovementActionDto {
  id: number;
  offeringId: number;
  termLabel: string;
  outcomeCode?: string | null;
  finding: string;
  action: string;
  baselineRate?: number | null;
  status: ImprovementActionStatus;
  effectNote?: string | null;
  sourceSuggestionId?: number | null;
  createdByName?: string | null;
  createdAt: string;
  followUps: { offeringId: number; termLabel: string; successRate?: number | null; change?: number | null }[];
}

export interface ImprovementActionsResponse {
  offeringId: number;
  courseCode: string;
  courseName: string;
  termLabel: string;
  currentOutcomeRates: OutcomeRateDto[];
  actions: ImprovementActionDto[];
}

export interface QuestionUsageDto {
  examId: number;
  offeringId: number;
  termLabel: string;
  examLabel: string;
  questionNumber: number;
  successRate?: number | null;
  participantCount: number;
}

export interface QuestionBankItemDto {
  id: number;
  text: string;
  optionsText?: string | null;
  correctAnswer?: string | null;
  points?: number | null;
  outcomeCodes?: string | null;
  createdAt: string;
  averageSuccessRate?: number | null;
  usages: QuestionUsageDto[];
}

export interface QuestionBankResponse {
  courseId: number;
  courseCode: string;
  courseName: string;
  offeringExams: { examId: number; label: string; questionCount: number }[];
  items: QuestionBankItemDto[];
}

export const IMPROVEMENT_STATUS_LABELS: Record<ImprovementActionStatus, string> = {
  Planned: 'Planlandı',
  Applied: 'Uygulandı',
  Evaluated: 'Etkisi değerlendirildi',
};

const base = (offeringId: number) => `/offerings/${offeringId}`;

export const improvementApi = {
  getActions: async (offeringId: number) =>
    (await apiClient.get<ImprovementActionsResponse>(`${base(offeringId)}/improvement-actions`)).data,
  createAction: async (
    offeringId: number,
    payload: { outcomeCode?: string | null; finding: string; action: string; baselineRate?: number | null; sourceSuggestionId?: number | null }
  ) => (await apiClient.post<ImprovementActionDto>(`${base(offeringId)}/improvement-actions`, payload)).data,
  updateAction: async (
    offeringId: number,
    id: number,
    payload: { finding: string; action: string; status: ImprovementActionStatus; effectNote?: string | null }
  ) => (await apiClient.put<ImprovementActionDto>(`${base(offeringId)}/improvement-actions/${id}`, payload)).data,
  getQuestionBank: async (offeringId: number) =>
    (await apiClient.get<QuestionBankResponse>(`${base(offeringId)}/question-bank`)).data,
  createQuestion: async (
    offeringId: number,
    payload: {
      text: string;
      optionsText?: string | null;
      correctAnswer?: string | null;
      points?: number | null;
      outcomeCodes?: string | null;
      examId?: number | null;
      questionNumber?: number | null;
    }
  ) => (await apiClient.post<QuestionBankItemDto>(`${base(offeringId)}/question-bank`, payload)).data,
  addUsage: async (offeringId: number, itemId: number, examId: number, questionNumber: number) =>
    (await apiClient.post<QuestionBankItemDto>(`${base(offeringId)}/question-bank/${itemId}/usages`, { examId, questionNumber })).data,
};
