import axios from 'axios';
import type {
  AnswerKeyResponse,
  AssignRoleRequest,
  AuditLogDto,
  BolognaCourseOutcomesResponse,
  CatalogCourseDto,
  CreateTermRequest,
  CreateUserResponse,
  DepartmentDto,
  EvaluationType,
  ExamAnalysisResponse,
  ExamStudentDto,
  ExamSummaryDto,
  ExamType,
  GradingRuleDto,
  LearningOutcomeDto,
  LetterGradeRangeDto,
  LoginResponse,
  MatchingSummaryResponse,
  MeProfileDto,
  OfferingDto,
  OpticalFormSettingsDto,
  OpticalFormTemplateDto,
  OpticalPreviewItemDto,
  PagedResult,
  PasswordResetApprovalResponse,
  PasswordResetRequestDto,
  PasswordResetStatus,
  RoleAssignmentDto,
  SaveCatalogCourseRequest,
  SaveDepartmentRequest,
  SaveUserRequest,
  ScoresOverviewResponse,
  TemporaryPasswordResponse,
  TermDto,
  TermEvaluationResponse,
  UploadFilesResponse,
  UserDirectoryItemDto,
  UserDto,
  UserInfoDto,
} from '../types';

export const TOKEN_STORAGE_KEY = 'selcuk_sds_token';
export const USER_STORAGE_KEY = 'selcuk_sds_user';

export const apiClient = axios.create({
  baseURL: '/api',
  headers: {
    'Content-Type': 'application/json',
  },
});

apiClient.interceptors.request.use((config) => {
  const token = localStorage.getItem(TOKEN_STORAGE_KEY);
  if (token) {
    config.headers.Authorization = `Bearer ${token}`;
  }
  return config;
});

/** Backend'in "oturum artık geçersiz" anlamına gelen 401 kodları. */
export const SESSION_INVALID_CODES = ['SESSION_STALE', 'USER_INACTIVE', 'USER_NOT_FOUND'];

/** Oturum geçersiz olduğunda çağrılacak dinleyici (AuthContext kaydeder). */
let sessionInvalidHandler: ((message?: string) => void) | null = null;

export function setSessionInvalidHandler(handler: ((message?: string) => void) | null): void {
  sessionInvalidHandler = handler;
}

export function getErrorCode(err: unknown): string | undefined {
  if (!axios.isAxiosError(err)) return undefined;
  const data = err.response?.data as { code?: string } | undefined;
  return data?.code;
}

apiClient.interceptors.response.use(
  (response) => response,
  (error) => {
    if (axios.isAxiosError(error) && error.response?.status === 401) {
      const code = getErrorCode(error);
      const hadToken = !!localStorage.getItem(TOKEN_STORAGE_KEY);
      const isLogin = (error.config?.url ?? '').includes('/auth/login');
      if (hadToken && !isLogin && (code === undefined || SESSION_INVALID_CODES.includes(code))) {
        sessionInvalidHandler?.(extractErrorMessage(error, 'Oturumunuz sona erdi. Lütfen tekrar giriş yapın.'));
      }
    }
    return Promise.reject(error);
  }
);

export function extractErrorMessage(err: unknown, fallback = 'İşlem sırasında bir hata oluştu.'): string {
  if (axios.isAxiosError(err)) {
    const data = err.response?.data as
      | { detail?: string; title?: string; message?: string; errors?: Record<string, string[]> }
      | undefined;
    if (data?.errors) {
      const messages = Object.values(data.errors).flat();
      if (messages.length > 0) {
        return messages.join(' ');
      }
    }
    if (data?.detail) return data.detail;
    if (data?.message) return data.message;
    if (data?.title) return data.title;
  }
  if (err instanceof Error) return err.message;
  return fallback;
}

// ==================== DOMAIN VALIDATION & STEPPER HELPERS ====================

/**
 * 5 adımlı Sınav Giriş Sihirbazı (Stepper) ilerleme kilidi doğrulaması:
 * - Adım 1 (Dosya Yükleme): her zaman erişilebilir.
 * - Adım 2 (Cevap Anahtarı): Adım 1 tamamlanmış olmalı (öğrenci listesi veya optik dosya yüklü ya da currentStep >= 2).
 * - Adım 3 (Veri Eşleştirme): Cevap anahtarı girilmiş veya currentStep >= 3 olmalı.
 * - Adım 4 (Not Düzenleme): Veri eşleştirme adımı tamamlanmış veya currentStep >= 4 olmalı.
 * - Adım 5 (Öğrenme Çıktıları): Not düzenleme adımı tamamlanmış veya currentStep >= 4 olmalı.
 */
export function canAdvanceToStep(
  targetStep: number,
  state: {
    currentStep: number;
    hasStudents: boolean;
    hasOptical: boolean;
    hasAnswerKey: boolean;
    evaluationType?: EvaluationType;
  }
): boolean {
  if (targetStep < 1 || targetStep > 5) return false;
  if (targetStep === 1) return true;
  if (targetStep <= state.currentStep) return true;

  const step1Ready =
    state.hasStudents && (state.evaluationType === 'OpenEnded' || state.hasOptical);
  if (state.evaluationType === 'OpenEnded') {
    return step1Ready;
  }
  if (targetStep === 2) {
    return step1Ready;
  }

  const step2Ready = step1Ready && state.hasAnswerKey;
  if (targetStep === 3) {
    return step2Ready;
  }

  if (targetStep === 4 || targetStep === 5) {
    return step2Ready && state.currentStep >= targetStep - 1;
  }

  return false;
}

/**
 * Harf notu ağırlık toplamı (%100) ve bütünleme kuralı doğrulaması.
 */
export function validateGradingWeights(
  midtermWeight: number,
  finalWeight: number
): { isValid: boolean; total: number; makeupWeight: number; error?: string } {
  const total = Number(midtermWeight) + Number(finalWeight);
  if (!Number.isFinite(midtermWeight) || !Number.isFinite(finalWeight)) {
    return {
      isValid: false,
      total: 0,
      makeupWeight: 0,
      error: 'Ağırlık değerleri sayısal olmalıdır.',
    };
  }
  if (midtermWeight < 0 || midtermWeight > 100 || finalWeight < 0 || finalWeight > 100) {
    return {
      isValid: false,
      total,
      makeupWeight: finalWeight,
      error: 'Vize ve Final ağırlıkları 0 ile 100 arasında olmalıdır.',
    };
  }
  if (total !== 100) {
    return {
      isValid: false,
      total,
      makeupWeight: finalWeight,
      error: `Vize (%${midtermWeight}) ve Final (%${finalWeight}) ağırlıkları toplamı %100 olmalıdır (Mevcut: %${total}).`,
    };
  }
  return {
    isValid: true,
    total: 100,
    makeupWeight: finalWeight,
  };
}

export const DEFAULT_LETTER_GRADE_RANGES: LetterGradeRangeDto[] = [
  { letter: 'AA', min: 90, max: 100 },
  { letter: 'BA', min: 85, max: 89 },
  { letter: 'BB', min: 75, max: 84 },
  { letter: 'CB', min: 70, max: 74 },
  { letter: 'CC', min: 60, max: 69 },
  { letter: 'DC', min: 50, max: 59 },
  { letter: 'FF', min: 0, max: 49 },
];

/**
 * Dönem sonu başarı puanı ve harf notu hesaplama (Bütünleme öğrenci lehine final yerine geçer).
 */
export function calculateTermScoreAndGrade(
  midtermScore: number | null | undefined,
  finalScore: number | null | undefined,
  makeupScore: number | null | undefined,
  midtermWeight = 40,
  finalWeight = 60,
  ranges: LetterGradeRangeDto[] = DEFAULT_LETTER_GRADE_RANGES
): {
  effectiveFinalScore: number;
  usedMakeup: boolean;
  termScore: number;
  letterGrade: string;
  status: 'Geçti' | 'Şartlı Geçti' | 'Kaldı';
} {
  const mid = midtermScore !== null && midtermScore !== undefined && midtermScore > 0 ? midtermScore : 0;
  const fin = finalScore !== null && finalScore !== undefined && finalScore > 0 ? finalScore : 0;
  const mkp = makeupScore !== null && makeupScore !== undefined && makeupScore > 0 ? makeupScore : 0;
  const effectiveFinalScore = Math.max(fin, mkp);
  const usedMakeup = makeupScore !== null && makeupScore !== undefined && makeupScore >= 0 && mkp > fin;

  const rawTerm = mid * (midtermWeight / 100) + effectiveFinalScore * (finalWeight / 100);
  const clamped = Math.min(100, Math.max(0, Math.round(rawTerm * 100) / 100));
  const roundedForGrade = Math.min(100, Math.max(0, Math.round(clamped)));

  const matched = ranges.find((r) => roundedForGrade >= r.min && roundedForGrade <= r.max);
  const letterGrade = matched?.letter ?? 'FF';
  const status =
    letterGrade === 'FF' ? 'Kaldı' : letterGrade === 'DC' ? 'Şartlı Geçti' : 'Geçti';

  return {
    effectiveFinalScore,
    usedMakeup,
    termScore: clamped,
    letterGrade,
    status,
  };
}

// ==================== AUTH API ====================

export const authApi = {
  login: async (email: string, password: string): Promise<LoginResponse> => {
    const { data } = await apiClient.post<LoginResponse>('/auth/login', { email, password });
    return data;
  },

  changePassword: async (
    currentPassword: string,
    newPassword: string,
    confirmNewPassword: string
  ): Promise<LoginResponse> => {
    const { data } = await apiClient.post<LoginResponse>('/auth/change-password', {
      currentPassword,
      newPassword,
      confirmNewPassword,
    });
    return data;
  },

  forgotPassword: async (email: string): Promise<{ message: string }> => {
    const { data } = await apiClient.post<{ message: string }>('/auth/forgot-password', { email });
    return data;
  },

  me: async (): Promise<UserInfoDto> => {
    const { data } = await apiClient.get<UserInfoDto>('/auth/me');
    return data;
  },
};

// ==================== PROFILE API ====================

export const meApi = {
  profile: async (): Promise<MeProfileDto> => {
    const { data } = await apiClient.get<MeProfileDto>('/me/profile');
    return data;
  },
};

// ==================== ORGANIZATION API ====================

export const termsApi = {
  list: async (): Promise<TermDto[]> => {
    const { data } = await apiClient.get<TermDto[]>('/terms');
    return data;
  },
  create: async (payload: CreateTermRequest): Promise<TermDto> => {
    const { data } = await apiClient.post<TermDto>('/terms', payload);
    return data;
  },
  advance: async (id: number): Promise<TermDto> => {
    const { data } = await apiClient.post<TermDto>(`/terms/${id}/advance`);
    return data;
  },
};

export const departmentsApi = {
  list: async (): Promise<DepartmentDto[]> => {
    const { data } = await apiClient.get<DepartmentDto[]>('/departments');
    return data;
  },
  create: async (payload: SaveDepartmentRequest): Promise<DepartmentDto> => {
    const { data } = await apiClient.post<DepartmentDto>('/departments', payload);
    return data;
  },
  update: async (id: number, payload: SaveDepartmentRequest): Promise<DepartmentDto> => {
    const { data } = await apiClient.put<DepartmentDto>(`/departments/${id}`, payload);
    return data;
  },
};

export const roleAssignmentsApi = {
  list: async (includeRevoked = false): Promise<RoleAssignmentDto[]> => {
    const { data } = await apiClient.get<RoleAssignmentDto[]>('/role-assignments', {
      params: { includeRevoked },
    });
    return data;
  },
  assign: async (payload: AssignRoleRequest): Promise<RoleAssignmentDto> => {
    const { data } = await apiClient.post<RoleAssignmentDto>('/role-assignments', payload);
    return data;
  },
  revoke: async (id: number): Promise<RoleAssignmentDto> => {
    const { data } = await apiClient.post<RoleAssignmentDto>(`/role-assignments/${id}/revoke`);
    return data;
  },
};

export const usersApi = {
  directory: async (): Promise<UserDirectoryItemDto[]> => {
    const { data } = await apiClient.get<UserDirectoryItemDto[]>('/users/directory');
    return data;
  },
  list: async (): Promise<UserDto[]> => {
    const { data } = await apiClient.get<UserDto[]>('/users');
    return data;
  },
  create: async (payload: SaveUserRequest): Promise<CreateUserResponse> => {
    const { data } = await apiClient.post<CreateUserResponse>('/users', payload);
    return data;
  },
  update: async (id: number, payload: SaveUserRequest): Promise<UserDto> => {
    const { data } = await apiClient.put<UserDto>(`/users/${id}`, payload);
    return data;
  },
  activate: async (id: number): Promise<UserDto> => {
    const { data } = await apiClient.post<UserDto>(`/users/${id}/activate`);
    return data;
  },
  deactivate: async (id: number): Promise<UserDto> => {
    const { data } = await apiClient.post<UserDto>(`/users/${id}/deactivate`);
    return data;
  },
  resetPassword: async (id: number): Promise<TemporaryPasswordResponse> => {
    const { data } = await apiClient.post<TemporaryPasswordResponse>(`/users/${id}/reset-password`);
    return data;
  },
};

export const passwordResetsApi = {
  list: async (status?: PasswordResetStatus): Promise<PasswordResetRequestDto[]> => {
    const { data } = await apiClient.get<PasswordResetRequestDto[]>('/password-resets', {
      params: status ? { status } : undefined,
    });
    return data;
  },
  approve: async (id: number): Promise<PasswordResetApprovalResponse> => {
    const { data } = await apiClient.post<PasswordResetApprovalResponse>(`/password-resets/${id}/approve`);
    return data;
  },
  reject: async (id: number): Promise<PasswordResetRequestDto> => {
    const { data } = await apiClient.post<PasswordResetRequestDto>(`/password-resets/${id}/reject`);
    return data;
  },
};

export const catalogCoursesApi = {
  list: async (params?: { departmentId?: number; search?: string }): Promise<CatalogCourseDto[]> => {
    const { data } = await apiClient.get<CatalogCourseDto[]>('/catalog-courses', { params });
    return data;
  },
  create: async (payload: SaveCatalogCourseRequest): Promise<CatalogCourseDto> => {
    const { data } = await apiClient.post<CatalogCourseDto>('/catalog-courses', payload);
    return data;
  },
  update: async (id: number, payload: SaveCatalogCourseRequest): Promise<CatalogCourseDto> => {
    const { data } = await apiClient.put<CatalogCourseDto>(`/catalog-courses/${id}`, payload);
    return data;
  },
  lookupBolognaOutcomes: async (
    courseCode: string,
    courseName?: string
  ): Promise<BolognaCourseOutcomesResponse> => {
    const { data } = await apiClient.get<BolognaCourseOutcomesResponse>('/catalog-courses/bologna-outcomes', {
      params: { courseCode, courseName },
    });
    return enhanceWithLiveBolognaIfNeeded(data, courseCode, courseName);
  },
};

export const offeringsApi = {
  list: async (params?: { termId?: number; mine?: boolean }): Promise<OfferingDto[]> => {
    const { data } = await apiClient.get<OfferingDto[]>('/offerings', { params });
    return data;
  },
  get: async (id: number): Promise<OfferingDto> => {
    const { data } = await apiClient.get<OfferingDto>(`/offerings/${id}`);
    return data;
  },
  create: async (payload: { courseId: number; termId: number }): Promise<OfferingDto> => {
    const { data } = await apiClient.post<OfferingDto>('/offerings', payload);
    return data;
  },
  addResponsible: async (offeringId: number, userId: number): Promise<OfferingDto> => {
    const { data } = await apiClient.post<OfferingDto>(`/offerings/${offeringId}/responsibles`, { userId });
    return data;
  },
  removeResponsible: async (offeringId: number, staffId: number): Promise<OfferingDto> => {
    const { data } = await apiClient.delete<OfferingDto>(`/offerings/${offeringId}/responsibles/${staffId}`);
    return data;
  },
  addAssistant: async (offeringId: number, userId: number): Promise<OfferingDto> => {
    const { data } = await apiClient.post<OfferingDto>(`/offerings/${offeringId}/assistants`, { userId });
    return data;
  },
  removeAssistant: async (offeringId: number, staffId: number): Promise<OfferingDto> => {
    const { data } = await apiClient.delete<OfferingDto>(`/offerings/${offeringId}/assistants/${staffId}`);
    return data;
  },
  listExams: async (offeringId: number): Promise<ExamSummaryDto[]> => {
    const { data } = await apiClient.get<ExamSummaryDto[]>(`/offerings/${offeringId}/exams`);
    return data;
  },
  getTermEvaluation: async (offeringId: number): Promise<TermEvaluationResponse> => {
    const { data } = await apiClient.get<TermEvaluationResponse>(`/offerings/${offeringId}/term-evaluation`);
    return data;
  },
  exportTermEvaluationExcel: async (offeringId: number): Promise<Blob> => {
    const { data } = await apiClient.get(`/offerings/${offeringId}/term-evaluation/export-excel`, {
      responseType: 'blob',
    });
    return data;
  },
};

export const auditLogsApi = {
  list: async (params?: {
    departmentId?: number;
    action?: string;
    from?: string;
    to?: string;
    page?: number;
    pageSize?: number;
  }): Promise<PagedResult<AuditLogDto>> => {
    const { data } = await apiClient.get<PagedResult<AuditLogDto>>('/audit-logs', { params });
    return data;
  },
};

// ==================== BOLOGNA LIVE PROXY PARSER ====================

let cachedBolognaCourseListHtml: string | null = null;

function normalizeTurkishText(value: string): string {
  return value
    .replace(/İ/g, 'i')
    .replace(/I/g, 'ı')
    .replace(/Ğ/g, 'ğ')
    .replace(/Ü/g, 'ü')
    .replace(/Ş/g, 'ş')
    .replace(/Ö/g, 'ö')
    .replace(/Ç/g, 'ç')
    .toLowerCase()
    .replace(/\s*\(\s*n[öo]\s*\+\s*i[öo]\s*\)/gi, '')
    .replace(/\s+/g, ' ')
    .trim();
}

function buildCandidateCourseCodes(rawCode: string): string[] {
  const digits = (rawCode || '').replace(/\D/g, '');
  if (!digits) return [];
  const candidates = new Set<string>([digits]);
  if (digits.length === 7 && digits.startsWith('3311')) {
    candidates.add('3301' + digits.slice(4));
  } else if (digits.length === 7 && digits.startsWith('3301')) {
    candidates.add('3311' + digits.slice(4));
  }
  return Array.from(candidates);
}

const BOLOGNA_PROGRAM_ID = 'teknoloji-bilgisayar_muhendisligi-bilgisayar_muhendisligi-lisans';

/**
 * Selçuk Bologna canlı akışı (Vite /bologna-proxy üzerinden):
 * 1) /tr/Dersler/{programId} listesinde ders satırı: <b>3301653</b> ... <a onclick="sDgetir('38233')">
 * 2) Ders içeriği: /Home/IDersAyrinti?id=38233&lang=tr&programId={programId}
 * 3) "DERS ÖĞRENİM ÇIKTILARI" tablosundaki D.Ö.Ç.1..N satırlarının "ÖĞRENİM ÇIKTI" sütunu okunur.
 */
async function fetchLiveBolognaOutcomesViaProxy(
  courseCode: string,
  courseName?: string
): Promise<BolognaCourseOutcomesResponse | null> {
  if (typeof window === 'undefined' || typeof DOMParser === 'undefined') {
    return null;
  }

  const candidateCodes = buildCandidateCourseCodes(courseCode);
  const normalizedName = courseName ? normalizeTurkishText(courseName) : '';

  try {
    if (!cachedBolognaCourseListHtml) {
      const listResp = await fetch(`/bologna-proxy/tr/Dersler/${BOLOGNA_PROGRAM_ID}`);
      if (listResp.ok) {
        cachedBolognaCourseListHtml = await listResp.text();
      }
    }
    if (!cachedBolognaCourseListHtml) return null;

    const parser = new DOMParser();
    const doc = parser.parseFromString(cachedBolognaCourseListHtml, 'text/html');

    const listed = Array.from(doc.querySelectorAll('tr'))
      .map((tr) => {
        const code = (tr.querySelector('td b')?.textContent || '').replace(/\s+/g, '');
        const anchor = tr.querySelector('a[onclick*="sDgetir"]');
        const idMatch = anchor?.getAttribute('onclick')?.match(/sDgetir\(\s*['"]?(\d+)/);
        const name = (anchor?.textContent || '').replace(/\s+/g, ' ').trim();
        return idMatch ? { code, id: idMatch[1], name } : null;
      })
      .filter((x): x is { code: string; id: string; name: string } => x !== null);

    let match = candidateCodes
      .map((code) => listed.find((c) => c.code === code))
      .find((c) => c !== undefined);

    if (!match && normalizedName.length >= 4) {
      match =
        listed.find((c) => normalizeTurkishText(c.name) === normalizedName) ??
        listed.find((c) => {
          const n = normalizeTurkishText(c.name);
          return n.length >= 4 && (n.includes(normalizedName) || normalizedName.includes(n));
        });
    }
    if (!match) return null;

    const detailPath = `/Home/IDersAyrinti?id=${encodeURIComponent(match.id)}&lang=tr&programId=${BOLOGNA_PROGRAM_ID}`;
    const detailResp = await fetch(`/bologna-proxy${detailPath}`);
    if (!detailResp.ok) return null;

    const detailDoc = parser.parseFromString(await detailResp.text(), 'text/html');

    // Yalnızca "DERS ÖĞRENİM ÇIKTILARI" tablosu (Program Çıktıları ilişki matrisi hariç)
    const outcomeTable = Array.from(detailDoc.querySelectorAll('table')).find((table) => {
      const head = normalizeTurkishText(table.querySelector('thead')?.textContent || '');
      return head.includes('ders öğrenim çıktıları') && !head.includes('program');
    });
    const scopeRows = Array.from((outcomeTable ?? detailDoc).querySelectorAll('tr'));

    const docLabelRegex = /^(?:D\.?\s*[ÖO]\.?\s*[ÇC]\.?|[ÖO]\.?\s*[ÇC]\.?)\s*\d+\.?$/i;
    const outcomes: string[] = [];
    for (const tr of scopeRows) {
      const cells = Array.from(tr.querySelectorAll('td'));
      if (cells.length < 2) continue;
      const label = (cells[0].textContent || '').replace(/\s+/g, ' ').trim();
      const text = (cells[1].textContent || '').replace(/\s+/g, ' ').trim();
      if (docLabelRegex.test(label) && text.length >= 8 && !outcomes.includes(text)) {
        outcomes.push(text);
      }
    }
    if (outcomes.length === 0) return null;

    return {
      courseCode: courseCode || match.code,
      courseName: courseName || match.name,
      sourceUrl: `https://bologna.selcuk.edu.tr${detailPath}`,
      fetchedFromLivePortal: true,
      outcomes,
    };
  } catch {
    return null;
  }
}

async function enhanceWithLiveBolognaIfNeeded(
  backendData: BolognaCourseOutcomesResponse,
  fallbackCode?: string,
  fallbackName?: string
): Promise<BolognaCourseOutcomesResponse> {
  // Backend zaten canlı Bologna'dan çektiyse doğrudan kullan
  if (backendData.fetchedFromLivePortal) {
    return backendData;
  }

  const code = backendData.courseCode || fallbackCode || '';
  const name = backendData.courseName || fallbackName || '';
  const liveData = await fetchLiveBolognaOutcomesViaProxy(code, name);
  if (liveData && liveData.outcomes.length > 0) {
    return { ...backendData, sourceUrl: liveData.sourceUrl, fetchedFromLivePortal: true, outcomes: liveData.outcomes };
  }

  return backendData;
}

export const examsApi = {
  createOrGet: async (
    offeringId: number,
    payload: {
      examType: ExamType;
      evaluationType: EvaluationType;
      maxScore?: number;
      questionCount?: number;
      bookletCount?: number;
    }
  ): Promise<ExamSummaryDto> => {
    const { data } = await apiClient.post<ExamSummaryDto>(`/offerings/${offeringId}/exams`, payload);
    return data;
  },

  get: async (examId: number): Promise<ExamSummaryDto> => {
    const { data } = await apiClient.get<ExamSummaryDto>(`/exams/${examId}`);
    return data;
  },

  updateEvaluationType: async (
    examId: number,
    evaluationType: EvaluationType
  ): Promise<ExamSummaryDto> => {
    const { data } = await apiClient.put<ExamSummaryDto>(
      `/exams/${examId}/evaluation-type`,
      { evaluationType }
    );
    return data;
  },

  uploadFiles: async (
    examId: number,
    files: { classListFile?: File | null; opticalFile?: File | null }
  ): Promise<UploadFilesResponse> => {
    const formData = new FormData();
    if (files.classListFile) {
      formData.append('classListFile', files.classListFile);
    }
    if (files.opticalFile) {
      formData.append('opticalFile', files.opticalFile);
    }
    const { data } = await apiClient.post<UploadFilesResponse>(
      `/exams/${examId}/upload-files`,
      formData,
      {
        headers: { 'Content-Type': 'multipart/form-data' },
      }
    );
    return data;
  },

  getOpticalPreview: async (examId: number): Promise<OpticalPreviewItemDto[]> => {
    const { data } = await apiClient.get<OpticalPreviewItemDto[]>(`/exams/${examId}/optical-preview`);
    return data;
  },

  getAnswerKey: async (examId: number): Promise<AnswerKeyResponse> => {
    const { data } = await apiClient.get<AnswerKeyResponse>(`/exams/${examId}/answer-key`);
    return data;
  },

  saveAnswerKey: async (
    examId: number,
    payload: {
      maxScore: number;
      questionCount: number;
      bookletCount: number;
      distributePointsDynamically: boolean;
      allowMultipleCorrectOptions: boolean;
      booklets: {
        bookletType: string;
        rawAnswers?: string | null;
        questions?: {
          questionNumber: number;
          correctOptions: string;
          pointValue?: number | null;
        }[];
      }[];
    }
  ): Promise<AnswerKeyResponse> => {
    const { data } = await apiClient.post<AnswerKeyResponse>(`/exams/${examId}/answer-key`, payload);
    return data;
  },

  getMatching: async (examId: number): Promise<MatchingSummaryResponse> => {
    const { data } = await apiClient.get<MatchingSummaryResponse>(`/exams/${examId}/match`);
    return data;
  },

  runMatch: async (examId: number, preserveManualMatches = false): Promise<MatchingSummaryResponse> => {
    const { data } = await apiClient.post<MatchingSummaryResponse>(
      `/exams/${examId}/match`,
      null,
      { params: { preserveManualMatches } }
    );
    return data;
  },

  manualMatch: async (
    examId: number,
    payload: {
      resetAll?: boolean;
      opticalRecordId?: number | null;
      examStudentId?: number | null;
      matches?: { opticalRecordId: number; examStudentId: number | null }[];
    }
  ): Promise<MatchingSummaryResponse> => {
    const { data } = await apiClient.put<MatchingSummaryResponse>(
      `/exams/${examId}/manual-match`,
      payload
    );
    return data;
  },

  resetMatches: async (examId: number): Promise<MatchingSummaryResponse> => {
    const { data } = await apiClient.post<MatchingSummaryResponse>(`/exams/${examId}/reset-matches`);
    return data;
  },

  markUnmatchedAbsent: async (examId: number): Promise<MatchingSummaryResponse> => {
    const { data } = await apiClient.post<MatchingSummaryResponse>(
      `/exams/${examId}/mark-unmatched-absent`
    );
    return data;
  },

  getScores: async (examId: number): Promise<ScoresOverviewResponse> => {
    const { data } = await apiClient.get<ScoresOverviewResponse>(`/exams/${examId}/scores`);
    return data;
  },

  calculateScores: async (examId: number): Promise<ScoresOverviewResponse> => {
    const { data } = await apiClient.post<ScoresOverviewResponse>(`/exams/${examId}/calculate-scores`);
    return data;
  },

  uploadProjectScores: async (examId: number, excelFile: File): Promise<ScoresOverviewResponse> => {
    const formData = new FormData();
    formData.append('excelFile', excelFile);
    const { data } = await apiClient.post<ScoresOverviewResponse>(
      `/exams/${examId}/project-scores`,
      formData,
      {
        headers: { 'Content-Type': 'multipart/form-data' },
      }
    );
    return data;
  },

  applyBonus: async (
    examId: number,
    payload: { bonusScore: number; additive?: boolean; studentIds?: number[] | null }
  ): Promise<ScoresOverviewResponse> => {
    const { data } = await apiClient.post<ScoresOverviewResponse>(`/exams/${examId}/bonus`, payload);
    return data;
  },

  updateStudentScore: async (
    examId: number,
    studentId: number,
    payload: {
      rawScore?: number | null;
      projectScore?: number | null;
      bonusScore?: number | null;
      manualAdjustment?: number | null;
      finalExamScore?: number | null;
      reason?: string | null;
    }
  ): Promise<ExamStudentDto> => {
    const { data } = await apiClient.put<ExamStudentDto>(
      `/exams/${examId}/students/${studentId}/score`,
      payload
    );
    return data;
  },

  batchUpdateScores: async (
    examId: number,
    items: {
      studentId: number;
      projectScore?: number | null;
      bonusScore?: number | null;
      manualAdjustment?: number | null;
      finalExamScore?: number | null;
    }[],
    reason?: string | null
  ): Promise<ScoresOverviewResponse> => {
    const { data } = await apiClient.put<ScoresOverviewResponse>(`/exams/${examId}/scores`, {
      items,
      reason: reason || undefined,
    });
    return data;
  },

  getLearningOutcomes: async (examId: number): Promise<LearningOutcomeDto[]> => {
    const { data } = await apiClient.get<LearningOutcomeDto[]>(
      `/exams/${examId}/learning-outcomes`
    );
    return data;
  },

  getBolognaOutcomes: async (examId: number): Promise<BolognaCourseOutcomesResponse> => {
    const { data } = await apiClient.get<BolognaCourseOutcomesResponse>(
      `/exams/${examId}/bologna-outcomes`
    );
    return enhanceWithLiveBolognaIfNeeded(data);
  },

  completeExam: async (
    examId: number,
    learningOutcomes?: { description: string; mappedQuestionNumbers: number[] }[],
    questionCount?: number
  ): Promise<ExamSummaryDto> => {
    const { data } = await apiClient.post<ExamSummaryDto>(`/exams/${examId}/complete`, {
      questionCount,
      learningOutcomes,
    });
    return data;
  },

  getAnalysis: async (
    examId: number,
    params?: { studentId?: number; studentNumber?: string }
  ): Promise<ExamAnalysisResponse> => {
    const { data } = await apiClient.get<ExamAnalysisResponse>(`/exams/${examId}/analysis`, {
      params,
    });
    return data;
  },

  exportExcel: async (examId: number): Promise<Blob> => {
    const { data } = await apiClient.get(`/exams/${examId}/export-excel`, {
      responseType: 'blob',
    });
    return data;
  },
};

// ==================== FACULTY SETTINGS API ====================

export const adminApi = {
  getGradingRules: async (): Promise<GradingRuleDto> => {
    const { data } = await apiClient.get<GradingRuleDto>('/admin/grading-rules');
    return data;
  },

  updateGradingRules: async (payload: {
    schemeName?: string;
    midtermWeight: number;
    finalWeight: number;
    makeupWeight?: number;
    letterGradeRanges?: { letter: string; min: number; max: number }[];
  }): Promise<GradingRuleDto> => {
    const { data } = await apiClient.put<GradingRuleDto>('/admin/grading-rules', payload);
    return data;
  },

  getOpticalSettings: async (): Promise<OpticalFormSettingsDto> => {
    const { data } = await apiClient.get<OpticalFormSettingsDto>('/admin/optical-settings');
    return data;
  },

  updateOpticalSettings: async (
    payload: Omit<OpticalFormSettingsDto, 'id'>
  ): Promise<OpticalFormSettingsDto> => {
    const { data } = await apiClient.put<OpticalFormSettingsDto>('/admin/optical-settings', payload);
    return data;
  },

  listOpticalForms: async (): Promise<OpticalFormTemplateDto[]> => {
    const { data } = await apiClient.get<OpticalFormTemplateDto[]>('/admin/optical-forms');
    return data;
  },

  createOpticalForm: async (payload: {
    name: string;
    isActive?: boolean;
    studentNoStart: number;
    studentNoEnd: number;
    examTypeCol: number;
    fullNameStart: number;
    fullNameEnd: number;
    bookletCol: number;
    answersStart: number;
    questionCount: number;
  }): Promise<OpticalFormTemplateDto> => {
    const { data } = await apiClient.post<OpticalFormTemplateDto>('/admin/optical-forms', payload);
    return data;
  },

  updateOpticalForm: async (
    id: number,
    payload: {
      name: string;
      isActive?: boolean;
      studentNoStart: number;
      studentNoEnd: number;
      examTypeCol: number;
      fullNameStart: number;
      fullNameEnd: number;
      bookletCol: number;
      answersStart: number;
      questionCount: number;
    }
  ): Promise<OpticalFormTemplateDto> => {
    const { data } = await apiClient.put<OpticalFormTemplateDto>(
      `/admin/optical-forms/${id}`,
      payload
    );
    return data;
  },

  setActiveOpticalForm: async (id: number): Promise<OpticalFormTemplateDto> => {
    const { data } = await apiClient.post<OpticalFormTemplateDto>(
      `/admin/optical-forms/${id}/set-active`
    );
    return data;
  },

  deleteOpticalForm: async (id: number): Promise<void> => {
    await apiClient.delete(`/admin/optical-forms/${id}`);
  },
};
