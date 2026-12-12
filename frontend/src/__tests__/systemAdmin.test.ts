import { describe, expect, it } from 'vitest';
import { buildNavItems, isPureSystemAdmin, landingPath } from '../lib/access';
import type { MeProfileDto } from '../types';

const profile = (over: Partial<MeProfileDto>, isSystemAdmin = false): MeProfileDto =>
  ({
    user: { id: 1, fullName: 'Admin', email: 'a@x', personnelId: '1', mustChangePassword: false, isFacultyManagement: false, isSystemAdmin },
    isFacultyManagement: false,
    headOfDepartments: [],
    offerings: [],
    ...over,
  }) as MeProfileDto;

describe('Sistem Admini (madde 12)', () => {
  it('lands on system administration and has no "Derslerim" menu', () => {
    const admin = profile({}, true);
    expect(isPureSystemAdmin(admin)).toBe(true);
    expect(landingPath(admin)).toBe('/system-admin');
    const keys = buildNavItems(admin).map((i) => i.key);
    expect(keys).toContain('system-admin');
    expect(keys).not.toContain('dashboard');
    expect(keys).not.toContain('faculty');
  });

  it('keeps academic menus for an admin who is also Dekanlık', () => {
    const both = profile({ isFacultyManagement: true }, true);
    expect(isPureSystemAdmin(both)).toBe(false);
    expect(landingPath(both)).toBe('/faculty');
    expect(buildNavItems(both).map((i) => i.key)).toEqual(expect.arrayContaining(['dashboard', 'faculty', 'system-admin']));
  });

  it('does not show system administration to other users', () => {
    expect(buildNavItems(profile({ isFacultyManagement: true })).map((i) => i.key)).not.toContain('system-admin');
  });
});
