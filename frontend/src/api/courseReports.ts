import { apiClient } from './client';

export type ReportStatus = 'Draft' | 'Submitted' | 'RevisionRequested';

export const REPORT_STATUS_LABELS: Record<ReportStatus, string> = {
  Draft: 'Taslak',
  Submitted: 'Bölüm Başkanlığına gönderildi',
  RevisionRequested: 'Revizyon istendi',
};

export interface CourseReportDto {
  id: number;
  offeringId: number;
  examId: number | null;
  title: string;
  status: ReportStatus;
  generalEvaluation: string | null;
  aiDraftEvaluation: string | null;
  aiModel: string | null;
  aiGeneratedAt: string | null;
  evaluationUpdatedAt: string | null;
  highSampleCount: number;
  middleSampleCount: number;
  lowSampleCount: number;
  submittedAt: string | null;
  submittedBy: string | null;
  submissionNote: string | null;
  reviewedAt: string | null;
  reviewedBy: string | null;
  reviewNote: string | null;
  examCompleted: boolean;
  canEdit: boolean;
  canReview: boolean;
  canSubmit: boolean;
}

export interface SubmittedReportListItemDto {
  id: number;
  offeringId: number;
  examId: number | null;
  courseCode: string;
  courseName: string;
  departmentName: string;
  academicYear: string;
  season: string;
  title: string;
  instructors: string;
  status: ReportStatus;
  submittedAt: string | null;
  reviewedAt: string | null;
  reviewNote: string | null;
}

export interface UpdateCourseReportRequest {
  generalEvaluation: string | null;
  highSampleCount: number;
  middleSampleCount: number;
  lowSampleCount: number;
}

const base = (offeringId: number, examId: number | null) =>
  examId ? `/exams/${examId}/report` : `/offerings/${offeringId}/term-report`;

export const courseReportsApi = {
  get: async (offeringId: number, examId: number | null): Promise<CourseReportDto> =>
    (await apiClient.get<CourseReportDto>(base(offeringId, examId))).data,
  update: async (offeringId: number, examId: number | null, body: UpdateCourseReportRequest): Promise<CourseReportDto> =>
    (await apiClient.put<CourseReportDto>(base(offeringId, examId), body)).data,
  aiDraft: async (examId: number): Promise<CourseReportDto> =>
    (await apiClient.post<CourseReportDto>(`/exams/${examId}/report/ai-draft`, {}, { timeout: 180000 })).data,
  submit: async (offeringId: number, examId: number | null, note: string): Promise<CourseReportDto> =>
    (await apiClient.post<CourseReportDto>(`${base(offeringId, examId)}/submit`, { note: note || null })).data,
  requestRevision: async (offeringId: number, examId: number | null, note: string): Promise<CourseReportDto> =>
    (await apiClient.post<CourseReportDto>(`${base(offeringId, examId)}/request-revision`, { note })).data,
  listForOffering: async (offeringId: number): Promise<CourseReportDto[]> =>
    (await apiClient.get<CourseReportDto[]>(`/offerings/${offeringId}/reports`)).data,
  listSubmitted: async (termId?: number): Promise<SubmittedReportListItemDto[]> =>
    (await apiClient.get<SubmittedReportListItemDto[]>('/report-submissions', { params: termId ? { termId } : {} })).data,
};
