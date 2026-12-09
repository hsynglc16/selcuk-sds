import { describe, expect, it } from 'vitest';
import { landingPath } from '../lib/access';
import type { MeProfileDto } from '../types';

const profile = (over: Partial<MeProfileDto>): MeProfileDto =>
  ({ isFacultyManagement: false, headOfDepartments: [], offerings: [], ...over }) as MeProfileDto;

describe('landingPath', () => {
  it('sends Dekanlık to the faculty panel', () => {
    expect(landingPath(profile({ isFacultyManagement: true }))).toBe('/faculty');
  });
  it('sends a department head to the department panel even when they also teach', () => {
    const head = profile({
      headOfDepartments: [{ id: 1, code: 'BM', name: 'Bilgisayar Mühendisliği' }] as MeProfileDto['headOfDepartments'],
      offerings: [{ offeringId: 4 }] as MeProfileDto['offerings'],
    });
    expect(landingPath(head)).toBe('/department');
  });
  it('sends an instructor to their courses', () => {
    expect(landingPath(profile({}))).toBe('/dashboard');
    expect(landingPath(null)).toBe('/dashboard');
  });
});
