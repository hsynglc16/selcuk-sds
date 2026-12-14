import axios from 'axios';
import type {
  AnswerKeyResponse,
  BookletMappingResponse,
  BookletQuestionMappingDto,
  ApplyImportResultDto,
  AssignRoleRequest,
  AuditLogDto,
  AuditLogFilterOptionsDto,
  BolognaImportDetailDto,
  BolognaImportSummaryDto,
  CatalogCourseDto,
  CreateOutcomeSetRequest,
  CreateTermRequest,
  CreateUserResponse,
  DepartmentDto,
  EvaluationType,
  ExamAnalysisResponse,
  ExamStudentDto,
  ExamSummaryDto,
  ExamType,
  FetchDetailsResultDto,
  GradingRuleDto,
  GradingRuleHistoryDto,
  ItemDecisionRequest,
  LearningOutcomeDto,
  LearningOutcomeSetDto,
  LetterGradeRangeDto,
  LoginResponse,
  MatchingSummaryResponse,
  MeProfileDto,
  OfferingDto,
  OfferingOutcomeSetDto,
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
  CreateHeadAccountRequest,
  UpdateFacultyAccountRequest,
  CredentialDeliveryDto,
  SendLoginCredentialsResponse,
  ScoresOverviewResponse,
  TemporaryPasswordResponse,
  TermDto,
  TermEvaluationResponse,
  UploadFilesResponse,
  UserDirectoryItemDto,
  UserDto,
  UserInfoDto,
  TermSetupPreviewDto,
  TermSetupResultDto,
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
  status: 'Geçti' | 'Şartlı Geçer' | 'Kaldı';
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
    letterGrade === 'FF' ? 'Kaldı' : letterGrade === 'DC' ? 'Şartlı Geçer' : 'Geçti';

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

  /** Zorunlu şifre değişimi (geçici / tek kullanımlık şifreyle girişten sonra): mevcut şifre sorulmaz. */
  setInitialPassword: async (newPassword: string, confirmNewPassword: string): Promise<LoginResponse> => {
    const { data } = await apiClient.post<LoginResponse>('/auth/set-initial-password', {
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
  /** İlk giriş turu: "Bir daha gösterme" tercihini kullanıcıya kaydeder. */
  updateOnboardingTour: async (hidden: boolean): Promise<UserInfoDto> => {
    const { data } = await apiClient.put<UserInfoDto>('/me/onboarding-tour', { hidden });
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
  /** Bologna site address set by the System Admin (default https://bolognayeni.selcuk.edu.tr). */
  bolognaSource: async (): Promise<{ baseUrl: string }> => {
    const { data } = await apiClient.get<{ baseUrl: string }>('/departments/bologna-source');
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

/** Result of refreshing Bologna-created accounts' e-mails from the university staff directory. */
export interface SyncDirectoryEmailsResult {
  updated: number;
  alreadyCorrect: number;
  notFound: string[];
  conflicts: string[];
}

export const usersApi = {
  syncDirectoryEmails: async (departmentId: number): Promise<SyncDirectoryEmailsResult> => {
    const { data } = await apiClient.post<SyncDirectoryEmailsResult>('/users/sync-directory-emails', null, {
      params: { departmentId },
      timeout: 120000,
    });
    return data;
  },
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
  remove: async (id: number): Promise<void> => {
    await apiClient.delete(`/users/${id}`);
  },
  resetPassword: async (id: number): Promise<TemporaryPasswordResponse> => {
    const { data } = await apiClient.post<TemporaryPasswordResponse>(`/users/${id}/reset-password`);
    return data;
  },
  credentialDelivery: async (): Promise<CredentialDeliveryDto> => {
    const { data } = await apiClient.get<CredentialDeliveryDto>('/users/credential-delivery');
    return data;
  },
  /** Bulk single-use credentials: e-mailed when SMTP is set up, otherwise returned once for a downloadable list. */
  sendLoginCredentials: async (userIds: number[]): Promise<SendLoginCredentialsResponse> => {
    const { data } = await apiClient.post<SendLoginCredentialsResponse>(
      '/users/send-login-credentials',
      { userIds },
      { timeout: 120000 }
    );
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

/** Dekanlık Paneli: kurumsal hesaplar (Dekanlık, başkan, başkan adayı, kadro bölümü olmayan) ve şifre talepleri. */
export const facultyAccountsApi = {
  listAccounts: async (): Promise<UserDto[]> => {
    const { data } = await apiClient.get<UserDto[]>('/faculty/accounts');
    return data;
  },
  createHeadCandidate: async (payload: CreateHeadAccountRequest): Promise<CreateUserResponse> => {
    const { data } = await apiClient.post<CreateUserResponse>('/faculty/accounts', payload);
    return data;
  },
  updateAccount: async (id: number, payload: UpdateFacultyAccountRequest): Promise<UserDto> => {
    const { data } = await apiClient.put<UserDto>(`/faculty/accounts/${id}`, payload);
    return data;
  },
  activateAccount: async (id: number): Promise<UserDto> => {
    const { data } = await apiClient.post<UserDto>(`/faculty/accounts/${id}/activate`);
    return data;
  },
  deactivateAccount: async (id: number): Promise<UserDto> => {
    const { data } = await apiClient.post<UserDto>(`/faculty/accounts/${id}/deactivate`);
    return data;
  },
  deleteAccount: async (id: number): Promise<void> => {
    await apiClient.delete(`/faculty/accounts/${id}`);
  },
  resetAccountPassword: async (id: number): Promise<TemporaryPasswordResponse> => {
    const { data } = await apiClient.post<TemporaryPasswordResponse>(`/faculty/accounts/${id}/reset-password`);
    return data;
  },
  listPasswordResets: async (status?: PasswordResetStatus): Promise<PasswordResetRequestDto[]> => {
    const { data } = await apiClient.get<PasswordResetRequestDto[]>('/faculty/password-resets', {
      params: status ? { status } : undefined,
    });
    return data;
  },
  approvePasswordReset: async (id: number): Promise<PasswordResetApprovalResponse> => {
    const { data } = await apiClient.post<PasswordResetApprovalResponse>(`/faculty/password-resets/${id}/approve`);
    return data;
  },
  rejectPasswordReset: async (id: number): Promise<PasswordResetRequestDto> => {
    const { data } = await apiClient.post<PasswordResetRequestDto>(`/faculty/password-resets/${id}/reject`);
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
  listOutcomeSets: async (courseId: number): Promise<LearningOutcomeSetDto[]> => {
    const { data } = await apiClient.get<LearningOutcomeSetDto[]>(`/catalog-courses/${courseId}/outcome-sets`);
    return data;
  },
  createOutcomeSet: async (courseId: number, payload: CreateOutcomeSetRequest): Promise<LearningOutcomeSetDto> => {
    const { data } = await apiClient.post<LearningOutcomeSetDto>(`/catalog-courses/${courseId}/outcome-sets`, payload);
    return data;
  },
};

export const offeringsApi = {
  list: async (params?: { termId?: number; mine?: boolean }): Promise<OfferingDto[]> => {
    const { data } = await apiClient.get<OfferingDto[]>('/offerings', { params });
    return data;
  },
  remove: async (id: number): Promise<void> => {
    await apiClient.delete(`/offerings/${id}`);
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
  upgradeOutcomeSet: async (offeringId: number): Promise<OfferingOutcomeSetDto> => {
    const { data } = await apiClient.post<OfferingOutcomeSetDto>(`/offerings/${offeringId}/outcome-set/upgrade`);
    return data;
  },
};

export interface AuditLogQuery {
  departmentId?: number;
  action?: string;
  from?: string;
  to?: string;
  userId?: number;
  offeringId?: number;
  page?: number;
  pageSize?: number;
}

export const auditLogsApi = {
  list: async (params?: AuditLogQuery): Promise<PagedResult<AuditLogDto>> => {
    const { data } = await apiClient.get<PagedResult<AuditLogDto>>('/audit-logs', { params });
    return data;
  },
  filterOptions: async (): Promise<AuditLogFilterOptionsDto> =>
    (await apiClient.get<AuditLogFilterOptionsDto>('/audit-logs/filter-options')).data,
  export: async (params?: AuditLogQuery): Promise<Blob> =>
    (await apiClient.get('/audit-logs/export', { params, responseType: 'blob' })).data,
};

// ==================== BOLOGNA IMPORT API ====================

export const bolognaImportsApi = {
  start: async (departmentId: number): Promise<BolognaImportSummaryDto> => {
    const { data } = await apiClient.post<BolognaImportSummaryDto>(`/departments/${departmentId}/bologna-imports`);
    return data;
  },
  current: async (departmentId: number): Promise<BolognaImportSummaryDto | null> => {
    const { data } = await apiClient.get<BolognaImportSummaryDto | null>(
      `/departments/${departmentId}/bologna-imports/current`
    );
    return data || null;
  },
  fetchDetails: async (batchId: number, take = 10): Promise<FetchDetailsResultDto> => {
    const { data } = await apiClient.post<FetchDetailsResultDto>(`/bologna-imports/${batchId}/fetch-details`, null, {
      params: { take },
    });
    return data;
  },
  get: async (batchId: number): Promise<BolognaImportDetailDto> => {
    const { data } = await apiClient.get<BolognaImportDetailDto>(`/bologna-imports/${batchId}`);
    return data;
  },
  decide: async (batchId: number, decisions: ItemDecisionRequest[]): Promise<number> => {
    const { data } = await apiClient.patch<number>(`/bologna-imports/${batchId}/items`, decisions);
    return data;
  },
  apply: async (batchId: number): Promise<ApplyImportResultDto> => {
    const { data } = await apiClient.post<ApplyImportResultDto>(`/bologna-imports/${batchId}/apply`);
    return data;
  },
  discard: async (batchId: number): Promise<number> => {
    const { data } = await apiClient.post<number>(`/bologna-imports/${batchId}/discard`);
    return data;
  },
  skipFailed: async (batchId: number): Promise<number> => {
    const { data } = await apiClient.post<number>(`/bologna-imports/${batchId}/skip-failed`);
    return data;
  },
};

/** `batchId` that the backend adds to a 409 IMPORT_IN_PROGRESS response. */
export function getConflictBatchId(err: unknown): number | undefined {
  if (!axios.isAxiosError(err)) return undefined;
  const id = (err.response?.data as { batchId?: unknown } | undefined)?.batchId;
  return typeof id === 'number' ? id : undefined;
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
          isCancelled?: boolean;
          isOpenEnded?: boolean;
        }[];
      }[];
      approve?: boolean;
    }
  ): Promise<AnswerKeyResponse> => {
    const { data } = await apiClient.post<AnswerKeyResponse>(`/exams/${examId}/answer-key`, payload);
    return data;
  },

  getBookletMapping: async (examId: number): Promise<BookletMappingResponse> =>
    (await apiClient.get<BookletMappingResponse>(`/exams/${examId}/booklet-mapping`)).data,

  saveBookletMapping: async (
    examId: number,
    items: BookletQuestionMappingDto[],
    confirm: boolean,
  ): Promise<BookletMappingResponse> =>
    (await apiClient.put<BookletMappingResponse>(`/exams/${examId}/booklet-mapping`, { items, confirm })).data,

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

  completeExam: async (
    examId: number,
    outcomeMappings: { learningOutcomeId: number; mappedQuestionNumbers: number[] }[],
    questionCount?: number
  ): Promise<ExamSummaryDto> => {
    const { data } = await apiClient.post<ExamSummaryDto>(`/exams/${examId}/complete`, {
      questionCount,
      outcomeMappings,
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
    passThreshold?: number;
    outcomeSuccessThreshold?: number;
    effectiveFromTermId?: number | null;
  }): Promise<GradingRuleDto> => {
    const { data } = await apiClient.put<GradingRuleDto>('/admin/grading-rules', payload);
    return data;
  },

  gradingRuleHistory: async (): Promise<GradingRuleHistoryDto[]> => {
    const { data } = await apiClient.get<GradingRuleHistoryDto[]>('/admin/grading-rules/history');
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

// ==================== BOLOGNA TERM SETUP API ====================

export const bolognaTermSetupApi = {
  preview: async (departmentId: number, termId: number): Promise<TermSetupPreviewDto> => {
    const { data } = await apiClient.get<TermSetupPreviewDto>(`/departments/${departmentId}/bologna-term-preview`, {
      params: { termId },
    });
    return data;
  },
  setup: async (departmentId: number, termId: number, bolognaCourseIds: string[]): Promise<TermSetupResultDto> => {
    const { data } = await apiClient.post<TermSetupResultDto>(`/departments/${departmentId}/bologna-term-setup`, {
      termId,
      bolognaCourseIds,
    });
    return data;
  },
};
