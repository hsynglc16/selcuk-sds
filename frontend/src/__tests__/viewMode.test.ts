import { describe, expect, it } from 'vitest';
import { profileForView } from '../context/AuthContext';
import { buildNavItems, getOfferingCapabilities, hasManagementAccess } from '../lib/access';
import type { MeProfileDto } from '../types';

const head: MeProfileDto = {
  user: { id: 1, email: 'h@x', fullName: 'Head', mustChangePassword: false } as MeProfileDto['user'],
  isFacultyManagement: true,
  headOfDepartments: [{ id: 3, code: 'BM', name: 'Bilgisayar' } as MeProfileDto['headOfDepartments'][number]],
  offerings: [{ offeringId: 10, role: 'Responsible' } as MeProfileDto['offerings'][number]],
};

describe('profileForView', () => {
  it('keeps institutional roles in the management view', () => {
    const p = profileForView(head, 'management');
    expect(hasManagementAccess(p)).toBe(true);
    expect(buildNavItems(p).map((i) => i.key)).toEqual(['dashboard', 'faculty', 'department', 'audit']);
  });

  it('shows only instructor rights in the instructor view', () => {
    const p = profileForView(head, 'instructor');
    expect(hasManagementAccess(p)).toBe(false);
    expect(buildNavItems(p).map((i) => i.key)).toEqual(['dashboard', 'audit']);
    expect(p?.offerings).toEqual(head.offerings);
    const other = getOfferingCapabilities(p, { id: 99, departmentId: 3, termStatus: 'Active' });
    expect(other.canManageResponsibles).toBe(false);
    expect(other.canManageAssistants).toBe(false);
  });

  it('passes null through', () => {
    expect(profileForView(null, 'instructor')).toBeNull();
  });
});
