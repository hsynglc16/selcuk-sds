import type { StaffMemberDto } from '../types';

/** Hand-signature line of a report: role label, academic title and name. Date and signature stay blank. */
export interface ReportSigner {
  role: string;
  title?: string | null;
  fullName: string;
}

export const RESPONSIBLE_SIGNER_ROLE = 'Dersin sorumlu öğretim elemanı';

/** Signers of a course report: every responsible instructor, or one blank line when none is assigned. */
export function signersFromStaff(staff: StaffMemberDto[] | undefined | null): ReportSigner[] {
  const signers = (staff ?? [])
    .filter((m) => m.role === 'Responsible')
    .map((m) => ({ role: RESPONSIBLE_SIGNER_ROLE, title: m.title ?? null, fullName: m.fullName }))
    .sort((a, b) => a.fullName.localeCompare(b.fullName, 'tr'));
  return signers.length > 0 ? signers : [{ role: RESPONSIBLE_SIGNER_ROLE, title: null, fullName: '' }];
}

/** "Unvan Ad Soyad"; empty when the post has no holder (the line is then filled in by hand). */
export function signerName(s: ReportSigner): string {
  if (!s.fullName.trim()) return '';
  return s.title?.trim() ? `${s.title.trim()} ${s.fullName}` : s.fullName;
}
