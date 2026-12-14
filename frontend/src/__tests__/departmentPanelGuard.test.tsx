// src/__tests__/departmentPanelGuard.test.tsx
import React from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import type { MeProfileDto } from '../types';

const auth = vi.hoisted(() => ({ profile: null as MeProfileDto | null }));

vi.mock('../context/AuthContext', () => ({
  AuthProvider: ({ children }: { children: React.ReactNode }) => <>{children}</>,
  useAuth: () => ({
    isAuthenticated: true,
    user: { id: 1, mustChangePassword: false },
    isLoading: false,
    profileLoading: false,
    profile: auth.profile,
    isFacultyManagement: !!auth.profile?.isFacultyManagement,
    hasManagementAccess: !!auth.profile?.isFacultyManagement || (auth.profile?.headOfDepartments.length ?? 0) > 0,
  }),
}));

// Pages are stubs: this test checks only where the router sends each role.
vi.mock('../pages/FacultyPanelPage', () => ({ FacultyPanelPage: () => <div>Dekanlık Paneli sayfası</div> }));
vi.mock('../pages/DepartmentPanelPage', () => ({ DepartmentPanelPage: () => <div>Bölüm Paneli sayfası</div> }));
vi.mock('../pages/BolognaTermSetupPage', () => ({ BolognaTermSetupPage: () => <div>Dönem kurulumu sayfası</div> }));
vi.mock('../pages/BolognaImportPage', () => ({ BolognaImportPage: () => <div>Bologna aktarım sayfası</div> }));
vi.mock('../pages/DashboardPage', () => ({ DashboardPage: () => <div>Derslerim sayfası</div> }));

import App from '../App';

const BM = { id: 1, code: 'BM', name: 'Bilgisayar Mühendisliği' };

const profile = (over: Partial<MeProfileDto>): MeProfileDto =>
  ({ user: { id: 1 }, isFacultyManagement: false, headOfDepartments: [], offerings: [], ...over }) as MeProfileDto;

const renderAt = (path: string, p: MeProfileDto) => {
  auth.profile = p;
  return render(
    <MemoryRouter initialEntries={[path]}>
      <App />
    </MemoryRouter>
  );
};

afterEach(() => {
  auth.profile = null;
});

describe('Bölüm Paneli rota koruması', () => {
  it.each(['/department', '/department/bologna-term-setup', '/department/bologna-imports/7'])(
    'Dekanlık %s adresine yazarak gidince Dekanlık Paneli açılır',
    async (path) => {
      renderAt(path, profile({ isFacultyManagement: true }));
      expect(await screen.findByText('Dekanlık Paneli sayfası')).toBeInTheDocument();
      expect(screen.queryByText(/Bölüm Paneli sayfası|Dönem kurulumu sayfası|Bologna aktarım sayfası/)).not.toBeInTheDocument();
    }
  );

  it('Bölüm başkanı Bölüm Paneli’ni açar', async () => {
    renderAt('/department', profile({ headOfDepartments: [BM] }));
    expect(await screen.findByText('Bölüm Paneli sayfası')).toBeInTheDocument();
  });

  it('Bölüm başkanı Bologna dönem kurulumunu açar', async () => {
    renderAt('/department/bologna-term-setup', profile({ headOfDepartments: [BM] }));
    expect(await screen.findByText('Dönem kurulumu sayfası')).toBeInTheDocument();
  });

  it('Rolü olmayan öğretim elemanı Derslerim’e döner', async () => {
    renderAt('/department', profile({}));
    expect(await screen.findByText('Derslerim sayfası')).toBeInTheDocument();
  });
});
