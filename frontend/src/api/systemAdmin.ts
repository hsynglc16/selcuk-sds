import { apiClient } from './client';
import type { CreateUserResponse, TemporaryPasswordResponse } from '../types';

export interface AdminAccountDto {
  id: number;
  fullName: string;
  email: string;
  personnelId: string;
  isActive: boolean;
  mustChangePassword: boolean;
  isFacultyManagement: boolean;
  isSystemAdmin: boolean;
  headOfDepartments: string[];
  createdAt: string;
}

export type AiKeySource = 'None' | 'Environment' | 'AdminScreen';

export interface AiSettingsDto {
  keySource: AiKeySource;
  maskedKey?: string | null;
  storedKeyUnreadable: boolean;
  model: string;
  defaultModel: string;
  updatedAt?: string | null;
  updatedBy?: string | null;
}

export interface AiTestResultDto {
  success: boolean;
  message: string;
  model: string;
  elapsedMs?: number | null;
}

export interface SystemInfoDto {
  environment: string;
  version: string;
  databaseProvider: string;
  appliedMigrations: number;
  pendingMigrations: number;
  activeUsers: number;
  faculties: number;
  departments: number;
  errorsLast7Days: number;
  aiKeySource: AiKeySource;
  serverTimeUtc: string;
}

/** SMTP (e-posta) durumu; kullanıcı adı ve şifre hiçbir zaman dönmez. */
export interface SmtpStatusDto {
  configured: boolean;
  host?: string | null;
  port: number;
  from?: string | null;
  enableSsl: boolean;
  loginUrlSet: boolean;
}

export interface CreateManagerPayload {
  fullName: string;
  email: string;
  personnelId: string;
  title?: string;
  role: 'FacultyManagement' | 'SystemAdmin';
}

/** HasHead: hesabı var; Directory: selcuk.edu.tr personel rehberinden geldi; diğerleri: elle girilir. */
export type DepartmentHeadSource = 'HasHead' | 'Directory' | 'NotInDirectory' | 'Unavailable';

export interface DeanRowDto {
  source: DepartmentHeadSource;
  currentName?: string | null;
  currentEmail?: string | null;
  fullName?: string | null;
  title?: string | null;
  email?: string | null;
}

/** departmentId null: rehberde başkanı olan ama sistemde henüz olmayan bölüm. */
export interface DepartmentHeadRowDto {
  departmentId: number | null;
  departmentName: string;
  source: DepartmentHeadSource;
  currentHeadName?: string | null;
  currentHeadEmail?: string | null;
  fullName?: string | null;
  title?: string | null;
  email?: string | null;
}

export interface DepartmentHeadsDto {
  dean: DeanRowDto;
  departments: DepartmentHeadRowDto[];
}

export interface CreateDepartmentHeadPayload {
  departmentId: number;
  fullName: string;
  title?: string;
  email: string;
  personnelId: string;
}

export interface BolognaSourceDto {
  baseUrl: string;
  defaultBaseUrl: string;
  isDefault: boolean;
  updatedAt?: string | null;
  updatedBy?: string | null;
}

export interface BolognaSourceTestDto {
  success: boolean;
  message: string;
  baseUrl: string;
  programId?: string | null;
  courseCount?: number | null;
  elapsedMs?: number | null;
}

const base = '/system-admin';

export const systemAdminApi = {
  accounts: async () => (await apiClient.get<AdminAccountDto[]>(`${base}/accounts`)).data,
  createAccount: async (payload: CreateManagerPayload) =>
    (await apiClient.post<CreateUserResponse>(`${base}/accounts`, payload)).data,
  setFacultyManagement: async (id: number, enabled: boolean) =>
    (await apiClient.put<AdminAccountDto>(`${base}/accounts/${id}/faculty-management`, { enabled })).data,
  setActive: async (id: number, value: boolean) =>
    (await apiClient.post<AdminAccountDto>(`${base}/accounts/${id}/active`, null, { params: { value } })).data,
  resetPassword: async (id: number) =>
    (await apiClient.post<TemporaryPasswordResponse>(`${base}/accounts/${id}/reset-password`)).data,
  deleteAccount: async (id: number) => {
    await apiClient.delete(`${base}/accounts/${id}`);
  },
  departmentHeads: async () => (await apiClient.get<DepartmentHeadsDto>(`${base}/department-heads`)).data,
  createDepartmentHead: async (payload: CreateDepartmentHeadPayload) =>
    (await apiClient.post<CreateUserResponse>(`${base}/department-heads`, payload)).data,
  aiSettings: async () => (await apiClient.get<AiSettingsDto>(`${base}/ai-settings`)).data,
  updateAiSettings: async (payload: { apiKey?: string; clearKey?: boolean; model?: string }) =>
    (await apiClient.put<AiSettingsDto>(`${base}/ai-settings`, payload)).data,
  testAi: async () => (await apiClient.post<AiTestResultDto>(`${base}/ai-settings/test`)).data,
  bolognaSettings: async () => (await apiClient.get<BolognaSourceDto>(`${base}/bologna-settings`)).data,
  updateBolognaSettings: async (baseUrl: string) =>
    (await apiClient.put<BolognaSourceDto>(`${base}/bologna-settings`, { baseUrl })).data,
  testBologna: async (payload: { baseUrl?: string; programId?: string }) =>
    (await apiClient.post<BolognaSourceTestDto>(`${base}/bologna-settings/test`, payload)).data,
  systemInfo: async () => (await apiClient.get<SystemInfoDto>(`${base}/system-info`)).data,
  emailStatus: async () => (await apiClient.get<SmtpStatusDto>(`${base}/email-status`)).data,
};

export const AI_KEY_SOURCE_LABELS: Record<AiKeySource, string> = {
  None: 'Tanımlı değil (manuel mod)',
  Environment: 'Sunucu ortam değişkeni (Gemini__ApiKey)',
  AdminScreen: 'Bu ekrandan girildi (veritabanında şifreli)',
};
