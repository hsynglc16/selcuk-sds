import type { MeProfileDto, StaffRole, TermSeason, TermStatus } from '../types';

/**
 * Pure UI permission helpers. They mirror backend `AccessRules` (spec B.3) only to decide
 * what to show; the backend remains the single source of truth and enforces every rule.
 */

export interface NavItem {
  key: 'dashboard' | 'faculty' | 'department' | 'audit' | 'system-admin';
  label: string;
  to: string;
}

export function isFacultyManagement(profile: MeProfileDto | null | undefined): boolean {
  return !!profile?.isFacultyManagement;
}

export function isDepartmentHead(profile: MeProfileDto | null | undefined): boolean {
  return (profile?.headOfDepartments.length ?? 0) > 0;
}

/** Bölüm Paneli yalnızca bölüm başkanına açıktır; Dekanlık oraya hiçbir şekilde erişemez (backend 403 döner). */
export function canOpenDepartmentPanel(profile: MeProfileDto | null | undefined): boolean {
  return isDepartmentHead(profile);
}

/** Where a user who may not open the department panel is sent instead. */
export function departmentPanelFallback(profile: MeProfileDto | null | undefined): string {
  return isFacultyManagement(profile) ? '/faculty' : '/dashboard';
}

/** Dekanlık or Bölüm Başkanı (institutional view). Only a department head may open the department panel. */
export function hasManagementAccess(profile: MeProfileDto | null | undefined): boolean {
  return isFacultyManagement(profile) || isDepartmentHead(profile);
}

/**
 * Where a user lands after sign-in: Dekanlık → faculty panel, department head → department panel,
 * everyone else → their own courses. Management users switch to "Derslerim" from the header.
 */
/** Bilgi İşlem Yöneticisi (Sistem Admini, madde 12). */
export function isSystemAdmin(profile: MeProfileDto | null | undefined): boolean {
  return !!profile?.user?.isSystemAdmin;
}

/** Yalnızca teknik yönetim yetkisi olan hesap: akademik rolü ve atandığı ders yok. */
export function isPureSystemAdmin(profile: MeProfileDto | null | undefined): boolean {
  return isSystemAdmin(profile) && !hasManagementAccess(profile) && (profile?.offerings?.length ?? 0) === 0;
}

export function landingPath(profile: MeProfileDto | null | undefined): string {
  if (isPureSystemAdmin(profile)) return '/system-admin';
  if (isFacultyManagement(profile)) return '/faculty';
  if (canOpenDepartmentPanel(profile)) return '/department';
  return '/dashboard';
}

export function buildNavItems(profile: MeProfileDto | null | undefined): NavItem[] {
  const items: NavItem[] = isPureSystemAdmin(profile) ? [] : [{ key: 'dashboard', label: 'Derslerim', to: '/dashboard' }];
  if (isSystemAdmin(profile)) {
    items.push({ key: 'system-admin', label: 'Sistem Yönetimi', to: '/system-admin' });
  }
  if (isFacultyManagement(profile)) {
    items.push({ key: 'faculty', label: 'Dekanlık Paneli', to: '/faculty' });
  }
  if (canOpenDepartmentPanel(profile)) {
    items.push({ key: 'department', label: 'Bölüm Paneli', to: '/department' });
  }
  // Madde 8: her rol kendi kapsamındaki işlem kayıtlarını görür (öğretim elemanı: kendisi + yardımcıları).
  if (profile) items.push({ key: 'audit', label: 'İşlem Kayıtları', to: '/audit-logs' });
  return items;
}

export interface OfferingCapabilities {
  /** The caller's staff role on this offering, if assigned. */
  staffRole: StaffRole | null;
  /** Create exams, upload files, answer keys, matching, scoring (assigned + term Active). */
  canEditExams: boolean;
  /** Score correction in a Closed term (Responsible only, reason required). */
  canCorrectScores: boolean;
  /** Any score edit is possible; `requiresReason` tells whether a reason must be sent. */
  canEditScores: boolean;
  requiresReason: boolean;
  canManageAssistants: boolean;
  canManageResponsibles: boolean;
  /** Visible only through an institutional role (Dekanlık / Bölüm Başkanı). */
  isReadOnly: boolean;
  /** Move an Active-term offering to the newest outcome version (Responsible, head, Dekanlık). */
  canUpgradeOutcomeSet: boolean;
}

const WRITABLE_TERM: TermStatus[] = ['Draft', 'Active'];

export function getOfferingCapabilities(
  profile: MeProfileDto | null | undefined,
  offering: { id: number; departmentId: number; termStatus: TermStatus } | null | undefined
): OfferingCapabilities {
  const staffRole =
    profile && offering
      ? profile.offerings.find((o) => o.offeringId === offering.id)?.role ?? null
      : null;
  const status = offering?.termStatus;
  const headOfTarget =
    !!offering && !!profile?.headOfDepartments.some((d) => d.id === offering.departmentId);
  const termWritable = status !== undefined && WRITABLE_TERM.includes(status);

  const canEditExams = staffRole !== null && status === 'Active';
  const canCorrectScores = staffRole === 'Responsible' && status === 'Closed';

  return {
    staffRole,
    canEditExams,
    canCorrectScores,
    canEditScores: canEditExams || canCorrectScores,
    requiresReason: status === 'Closed',
    // Ders ekibi bölüm işidir: Dekanlık yalnızca görüntüler.
    canManageAssistants: (headOfTarget || staffRole === 'Responsible') && termWritable,
    canManageResponsibles: headOfTarget && termWritable,
    isReadOnly: staffRole === null,
    canUpgradeOutcomeSet:
      (isFacultyManagement(profile) || headOfTarget || staffRole === 'Responsible') && status === 'Active',
  };
}

/** Version change offered by the banner, or null when the offering already uses the newest set. */
export function outcomeSetUpgrade(
  offering: { outcomeSetVersionNo?: number | null; latestOutcomeSetVersionNo?: number | null } | null | undefined
): { from: number | null; to: number } | null {
  const latest = offering?.latestOutcomeSetVersionNo;
  if (!latest) return null;
  const current = offering?.outcomeSetVersionNo ?? null;
  return current === null || latest > current ? { from: current, to: latest } : null;
}

export const TERM_STATUS_LABELS: Record<TermStatus, string> = {
  Draft: 'Taslak',
  Active: 'Aktif',
  Closed: 'Kapalı',
  Archived: 'Arşiv',
};

export const TERM_SEASON_LABELS: Record<TermSeason, string> = {
  Fall: 'Güz',
  Spring: 'Bahar',
  Summer: 'Yaz',
};

export const STAFF_ROLE_LABELS: Record<StaffRole, string> = {
  Responsible: 'Sorumlu',
  Assistant: 'Yardımcı',
};

export function termLabel(term: { academicYear: string; season: TermSeason }): string {
  return `${term.academicYear} ${TERM_SEASON_LABELS[term.season]}`;
}

/** Next status in the forward-only lifecycle, or null when archived. */
export function nextTermStatus(status: TermStatus): TermStatus | null {
  switch (status) {
    case 'Draft':
      return 'Active';
    case 'Active':
      return 'Closed';
    case 'Closed':
      return 'Archived';
    default:
      return null;
  }
}

/**
 * Default term for pickers: the Active term whose dates include today, then any Active term,
 * then the first term in the list (the API returns newest first).
 */
export function pickDefaultTerm<T extends { status: TermStatus; startDate: string; endDate: string }>(
  terms: T[],
  today: Date = new Date()
): T | undefined {
  const day = today.toISOString().slice(0, 10);
  const active = terms.filter((t) => t.status === 'Active');
  return active.find((t) => t.startDate <= day && day <= t.endDate) ?? active[0] ?? terms[0];
}
