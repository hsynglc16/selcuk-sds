import { apiClient } from './client';
import type { PagedResult } from '../types';

export type OutcomeRelation = 'Primary' | 'Secondary';

export interface ParsedQuestionDto {
  number: number;
  text?: string | null;
  options: { a?: string | null; b?: string | null; c?: string | null; d?: string | null; e?: string | null };
  /** "A" or "A,C"; null when the document does not state it. */
  answer?: string | null;
  points?: number | null;
  unreadable: boolean;
  note?: string | null;
}

export interface ParseQuestionFileResponse {
  examId: number;
  fileName: string;
  model: string;
  modelVersion?: string | null;
  questions: ParsedQuestionDto[];
  warnings: string[];
}

export interface SuggestedOutcomeLinkDto {
  learningOutcomeId: number;
  code: string;
  relation: OutcomeRelation;
  share: number;
  rationale: string;
}

export interface SuggestOutcomeMappingResponse {
  examId: number;
  model: string;
  modelVersion?: string | null;
  suggestions: { questionNumber: number; outcomes: SuggestedOutcomeLinkDto[] }[];
  warnings: string[];
}

export type SuggestionStatus = 'Draft' | 'Accepted' | 'Edited' | 'Rejected';

export interface ImprovementSuggestionDto {
  id: number;
  examId: number;
  source: 'Ai' | 'Instructor';
  text: string;
  originalText?: string | null;
  relatedQuestionNumber?: number | null;
  relatedOutcomeId?: number | null;
  relatedOutcomeCode?: string | null;
  metric?: string | null;
  relatedOption?: string | null;
  citedRate?: number | null;
  status: SuggestionStatus;
  instructorNote?: string | null;
  model?: string | null;
  createdAt: string;
  reviewedAt?: string | null;
}

export interface GenerateImprovementSuggestionsResponse {
  examId: number;
  model: string;
  modelVersion?: string | null;
  generated: number;
  rejectedInconsistent: number;
  rejectedReasons: string[];
  suggestions: ImprovementSuggestionDto[];
}

export interface AiInvocationDto {
  id: number;
  occurredAt: string;
  userId?: number | null;
  userName?: string | null;
  examId?: number | null;
  feature: string;
  model: string;
  modelVersion?: string | null;
  promptSummary: string;
  inputSummary: string;
  succeeded: boolean;
  errorMessage?: string | null;
  durationMs: number;
}

export interface ErrorLogDto {
  id: number;
  occurredAt: string;
  method: string;
  path: string;
  statusCode: number;
  exceptionType: string;
  message: string;
  traceId?: string | null;
  userId?: number | null;
}

const base = (examId: number) => `/exams/${examId}/ai`;

export const aiApi = {
  parseQuestionFile: async (examId: number, file: File): Promise<ParseQuestionFileResponse> => {
    const form = new FormData();
    form.append('file', file);
    const { data } = await apiClient.post<ParseQuestionFileResponse>(`${base(examId)}/parse-question-file`, form, {
      headers: { 'Content-Type': 'multipart/form-data' },
      timeout: 180000,
    });
    return data;
  },
  suggestOutcomeMapping: async (
    examId: number,
    questions: { number: number; text?: string | null }[]
  ): Promise<SuggestOutcomeMappingResponse> =>
    (await apiClient.post<SuggestOutcomeMappingResponse>(`${base(examId)}/suggest-outcome-mapping`, { questions }, { timeout: 180000 }))
      .data,
  generateSuggestions: async (examId: number): Promise<GenerateImprovementSuggestionsResponse> =>
    (await apiClient.post<GenerateImprovementSuggestionsResponse>(`${base(examId)}/improvement-suggestions`, null, { timeout: 180000 }))
      .data,
  listSuggestions: async (examId: number): Promise<ImprovementSuggestionDto[]> =>
    (await apiClient.get<ImprovementSuggestionDto[]>(`${base(examId)}/improvement-suggestions`)).data,
  accept: async (examId: number, id: number, instructorNote?: string) =>
    (await apiClient.post<ImprovementSuggestionDto>(`${base(examId)}/improvement-suggestions/${id}/accept`, { instructorNote })).data,
  reject: async (examId: number, id: number, instructorNote?: string) =>
    (await apiClient.post<ImprovementSuggestionDto>(`${base(examId)}/improvement-suggestions/${id}/reject`, { instructorNote })).data,
  edit: async (examId: number, id: number, text: string, instructorNote?: string) =>
    (await apiClient.put<ImprovementSuggestionDto>(`${base(examId)}/improvement-suggestions/${id}`, { text, instructorNote })).data,
  addManual: async (
    examId: number,
    payload: { text: string; relatedQuestionNumber?: number | null; relatedOutcomeId?: number | null }
  ) => (await apiClient.post<ImprovementSuggestionDto>(`${base(examId)}/improvement-suggestions/manual`, payload)).data,
  invocations: async (page = 1): Promise<PagedResult<AiInvocationDto>> =>
    (await apiClient.get<PagedResult<AiInvocationDto>>('/ai/invocations', { params: { page, pageSize: 50 } })).data,
  errorLogs: async (page = 1): Promise<PagedResult<ErrorLogDto>> =>
    (await apiClient.get<PagedResult<ErrorLogDto>>('/error-logs', { params: { page, pageSize: 50 } })).data,
};
