import { apiClient } from './client';

export type AssessmentComponentType = 'Midterm' | 'Final' | 'Makeup' | 'Project' | 'Homework' | 'Lab' | 'Quiz';

export const COMPONENT_TYPE_LABELS: Record<AssessmentComponentType, string> = {
  Midterm: 'Ara sınav (Vize)',
  Final: 'Final',
  Makeup: 'Bütünleme',
  Project: 'Proje',
  Homework: 'Ödev',
  Lab: 'Uygulama / Lab',
  Quiz: 'Kısa sınav (Quiz)',
};

export const EXAM_BACKED_TYPES: AssessmentComponentType[] = ['Midterm', 'Final', 'Makeup'];

export interface AssessmentComponentDto {
  id: number;
  name: string;
  type: AssessmentComponentType;
  weight: number;
  replacesComponentId: number | null;
  orderNo: number;
  isExamBacked: boolean;
  examId: number | null;
  examCompleted: boolean;
  hasScores: boolean;
}

export interface AssessmentPlanDto {
  offeringId: number;
  components: AssessmentComponentDto[];
  letterGradeRanges: { letter: string; min: number; max: number }[];
  updatedAt: string;
}

export interface SaveAssessmentComponent {
  id: number | null;
  name: string;
  type: AssessmentComponentType;
  weight: number;
  replacesIndex: number | null;
}

export interface DirectScoreRowDto {
  studentNumber: string;
  fullName: string;
  score: number | null;
}

export interface DirectScoresDto {
  componentId: number;
  componentName: string;
  rows: DirectScoreRowDto[];
}

export interface TermComponentColumnDto {
  id: number;
  name: string;
  type: AssessmentComponentType;
  weight: number;
  replacesComponentId: number | null;
  isComplete: boolean;
}

export interface PlanTermStudentDto {
  studentNumber: string;
  fullName: string;
  componentScores: Record<string, number | null>;
  absentComponentIds: number[];
  replacedComponentIds: number[];
  termScore: number;
  letterGrade: string;
  status: string;
}

export interface PreviousTermSummaryDto {
  offeringId: number;
  academicYear: string;
  season: string;
  studentCount: number;
  classAverage: number;
  passRate: number;
  outcomeSetVersionNo: number | null;
  outcomeSetDiffers: boolean;
}

export interface PlanTermEvaluationResponse {
  offeringId: number;
  courseCode: string;
  courseName: string;
  academicYear: string;
  season: string;
  outcomeSetVersionNo: number | null;
  components: TermComponentColumnDto[];
  missingComponents: string[];
  totalStudents: number;
  classAverage: number;
  passRate: number;
  letterGradeDistribution: { letter: string; min: number; max: number; count: number; percentage: number }[];
  students: PlanTermStudentDto[];
  previousTerms: PreviousTermSummaryDto[];
}

export const assessmentApi = {
  getPlan: async (offeringId: number): Promise<AssessmentPlanDto> =>
    (await apiClient.get<AssessmentPlanDto>(`/offerings/${offeringId}/assessment-plan`)).data,
  savePlan: async (offeringId: number, components: SaveAssessmentComponent[]): Promise<AssessmentPlanDto> =>
    (await apiClient.put<AssessmentPlanDto>(`/offerings/${offeringId}/assessment-plan`, { components })).data,
  getScores: async (offeringId: number, componentId: number): Promise<DirectScoresDto> =>
    (await apiClient.get<DirectScoresDto>(`/offerings/${offeringId}/assessment-components/${componentId}/scores`)).data,
  saveScores: async (
    offeringId: number,
    componentId: number,
    rows: { studentNumber: string; fullName?: string | null; score: number | null }[],
    reason?: string,
  ): Promise<DirectScoresDto> =>
    (
      await apiClient.put<DirectScoresDto>(`/offerings/${offeringId}/assessment-components/${componentId}/scores`, {
        rows,
        reason: reason || null,
      })
    ).data,
  uploadScores: async (offeringId: number, componentId: number, file: File): Promise<DirectScoresDto> => {
    const form = new FormData();
    form.append('file', file);
    return (
      await apiClient.post<DirectScoresDto>(
        `/offerings/${offeringId}/assessment-components/${componentId}/scores/upload`,
        form,
        { headers: { 'Content-Type': 'multipart/form-data' } },
      )
    ).data;
  },
  evaluate: async (offeringId: number): Promise<PlanTermEvaluationResponse> =>
    (await apiClient.get<PlanTermEvaluationResponse>(`/offerings/${offeringId}/plan-term-evaluation`)).data,
  exportExcel: async (offeringId: number): Promise<Blob> =>
    (await apiClient.get(`/offerings/${offeringId}/plan-term-evaluation/export-excel`, { responseType: 'blob' })).data,
};

/** Sum of weights that count toward 100 (a replacing component does not). */
export function planWeightTotal(components: Pick<SaveAssessmentComponent, 'weight' | 'replacesIndex'>[]): number {
  return components.filter((c) => c.replacesIndex === null).reduce((sum, c) => sum + (Number(c.weight) || 0), 0);
}

/** Client-side mirror of AssessmentPlanRules (server stays authoritative). */
export function validatePlan(components: SaveAssessmentComponent[]): string[] {
  const errors: string[] = [];
  if (components.length === 0) errors.push('Planda en az bir bileşen olmalıdır.');
  const names = new Set<string>();
  components.forEach((c, i) => {
    const name = c.name.trim();
    if (!name) errors.push(`${i + 1}. bileşenin adı boş olamaz.`);
    const key = name.toLocaleLowerCase('tr-TR');
    if (name && names.has(key)) errors.push(`'${name}' adı birden fazla kez kullanılmış.`);
    names.add(key);
    if (c.type === 'Makeup' && (c.replacesIndex === null || components[c.replacesIndex]?.type !== 'Final')) {
      errors.push('Bütünleme bir final bileşeninin yerine geçmelidir.');
    }
  });
  for (const t of EXAM_BACKED_TYPES) {
    if (components.filter((c) => c.type === t).length > 1) {
      errors.push(`${COMPONENT_TYPE_LABELS[t]} bileşeni planda en fazla bir kez yer alabilir.`);
    }
  }
  const total = planWeightTotal(components);
  if (total !== 100) errors.push(`Ağırlıkların toplamı 100 olmalıdır (şu an ${total}).`);
  return errors;
}
