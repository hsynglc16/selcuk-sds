import { apiClient } from './client';

export type AssessmentComponentType = 'Midterm' | 'Final' | 'Makeup' | 'Project' | 'Homework' | 'Lab' | 'Quiz' | 'Bonus';

export const COMPONENT_TYPE_LABELS: Record<AssessmentComponentType, string> = {
  Midterm: 'Ara sınav (Vize)',
  Final: 'Final',
  Makeup: 'Bütünleme',
  Project: 'Proje',
  Homework: 'Ödev',
  Lab: 'Uygulama / Lab',
  Quiz: 'Kısa sınav (Quiz)',
  Bonus: 'Bonus (ek puan)',
};

/** Bir sınav grubuna (Vize/Final) dahil edilebilen türler. */
export const GROUPABLE_TYPES: AssessmentComponentType[] = ['Project', 'Homework', 'Lab', 'Quiz'];
export const MAX_BONUS_POINTS = 20;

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
  parentComponentId?: number | null;
  groupWeight?: number;
}

export interface AssessmentPlanDto {
  offeringId: number;
  components: AssessmentComponentDto[];
  letterGradeRanges: { letter: string; min: number; max: number }[];
  updatedAt: string;
  bonusMaxPoints?: number;
}

export interface SaveAssessmentComponent {
  id: number | null;
  name: string;
  type: AssessmentComponentType;
  weight: number;
  replacesIndex: number | null;
  parentIndex?: number | null;
  groupWeight?: number;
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
  parentComponentId?: number | null;
  groupWeight?: number;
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
  groupScores?: Record<string, number> | null;
  bonusApplied?: number;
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
  bonusMaxPoints?: number;
}

export const assessmentApi = {
  getPlan: async (offeringId: number): Promise<AssessmentPlanDto> =>
    (await apiClient.get<AssessmentPlanDto>(`/offerings/${offeringId}/assessment-plan`)).data,
  savePlan: async (
    offeringId: number,
    components: SaveAssessmentComponent[],
    bonusMaxPoints?: number,
  ): Promise<AssessmentPlanDto> =>
    (await apiClient.put<AssessmentPlanDto>(`/offerings/${offeringId}/assessment-plan`, { components, bonusMaxPoints })).data,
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

type WeightRow = Pick<SaveAssessmentComponent, 'weight' | 'replacesIndex' | 'type'> & { parentIndex?: number | null };

/** A component that counts toward the term's 100% split (not a replacer, not a group member, not bonus). */
export function isTopLevel(c: WeightRow): boolean {
  return c.replacesIndex === null && (c.parentIndex ?? null) === null && c.type !== 'Bonus';
}

/** Sum of term weights that must equal 100. */
export function planWeightTotal(components: WeightRow[]): number {
  return components.filter(isTopLevel).reduce((sum, c) => sum + (Number(c.weight) || 0), 0);
}

/** Group total for the head at index (head's own in-group weight + its members). Null when the head has no members. */
export function groupWeightTotal(components: SaveAssessmentComponent[], headIndex: number): number | null {
  const members = components.filter((c) => (c.parentIndex ?? null) === headIndex);
  if (members.length === 0) return null;
  return (Number(components[headIndex].groupWeight) || 0) + members.reduce((s, c) => s + (Number(c.groupWeight) || 0), 0);
}

/** Client-side mirror of AssessmentPlanRules (server stays authoritative). */
export function validatePlan(components: SaveAssessmentComponent[], bonusMaxPoints = 0): string[] {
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
    const parent = c.parentIndex ?? null;
    if (parent !== null) {
      if (!GROUPABLE_TYPES.includes(c.type)) {
        errors.push(`'${name}' bir sınav grubuna dahil edilemez.`);
      } else if (!['Midterm', 'Final'].includes(components[parent]?.type ?? '')) {
        errors.push(`'${name}' yalnızca Ara sınav (Vize) veya Final grubuna dahil edilebilir.`);
      }
      const gw = Number(c.groupWeight) || 0;
      if (gw < 1 || gw > 99) errors.push(`'${name}' bileşeninin grup içi ağırlığı 1–99 arasında olmalıdır.`);
    }
  });
  components.forEach((c, i) => {
    const groupTotal = groupWeightTotal(components, i);
    if (groupTotal !== null && groupTotal !== 100) {
      errors.push(`'${c.name}' grubundaki grup içi ağırlıkların toplamı 100 olmalıdır (şu an ${groupTotal}).`);
    }
  });
  for (const t of EXAM_BACKED_TYPES) {
    if (components.filter((c) => c.type === t).length > 1) {
      errors.push(`${COMPONENT_TYPE_LABELS[t]} bileşeni planda en fazla bir kez yer alabilir.`);
    }
  }
  const bonusCount = components.filter((c) => c.type === 'Bonus').length;
  if (bonusCount > 1) errors.push('Planda en fazla bir bonus bileşeni olabilir.');
  if (bonusMaxPoints < 0 || bonusMaxPoints > MAX_BONUS_POINTS) {
    errors.push(`Bonus üst sınırı 0–${MAX_BONUS_POINTS} puan arasında olmalıdır.`);
  } else if (bonusCount > 0 && bonusMaxPoints === 0) {
    errors.push("Bonus bileşeni varken bonus üst sınırı 0'dan büyük olmalıdır.");
  }
  const total = planWeightTotal(components);
  if (total !== 100) errors.push(`Dönem sonu ağırlıklarının toplamı 100 olmalıdır (şu an ${total}).`);
  return errors;
}
