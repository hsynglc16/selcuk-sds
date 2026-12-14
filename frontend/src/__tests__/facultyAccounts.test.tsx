// src/__tests__/facultyAccounts.test.tsx
import React from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type { DepartmentDto, PasswordResetRequestDto, UserDto } from '../types';

const facultyAccountsApi = vi.hoisted(() => ({
  listAccounts: vi.fn(),
  createHeadCandidate: vi.fn(),
  updateAccount: vi.fn(),
  activateAccount: vi.fn(),
  deactivateAccount: vi.fn(),
  deleteAccount: vi.fn(),
  resetAccountPassword: vi.fn(),
  listPasswordResets: vi.fn(),
  approvePasswordReset: vi.fn(),
  rejectPasswordReset: vi.fn(),
}));
const departmentsApi = vi.hoisted(() => ({ list: vi.fn() }));
const termsApi = vi.hoisted(() => ({ list: vi.fn() }));

vi.mock('../api/client', () => ({
  facultyAccountsApi,
  departmentsApi,
  termsApi,
  extractErrorMessage: (_err: unknown, fallback = 'hata') => fallback,
}));
vi.mock('../context/AuthContext', () => ({ useAuth: () => ({ user: { id: 99 } }) }));

import { MemoryRouter } from 'react-router-dom';
import { InstitutionalAccountsSection } from '../components/faculty/InstitutionalAccountsSection';
import { InstitutionalPasswordResetsSection } from '../components/faculty/InstitutionalPasswordResetsSection';
import { DepartmentReportPicker } from '../components/faculty/DepartmentReportPicker';

const BM: DepartmentDto = { id: 1, code: 'BM', name: 'Bilgisayar Mühendisliği', isActive: true, headUserId: 5, headFullName: 'Ayşe Başkan' };
const EEM: DepartmentDto = { id: 2, code: 'EEM', name: 'Elektrik-Elektronik Mühendisliği', isActive: true, headUserId: null, headFullName: null };

const head = (over: Partial<UserDto> = {}): UserDto => ({
  id: 5,
  personnelId: 'P5',
  fullName: 'Ayşe Başkan',
  title: 'Prof. Dr.',
  email: 'ayse@selcuk.edu.tr',
  homeDepartmentId: 1,
  homeDepartmentName: 'Bilgisayar Mühendisliği',
  isActive: true,
  mustChangePassword: false,
  createdAt: '2026-01-01T00:00:00Z',
  isFacultyManagement: false,
  headOfDepartmentIds: [1],
  isHeadCandidate: false,
  ...over,
});

const renderWithClient = (node: React.ReactNode) =>
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>{node}</QueryClientProvider>
  );

afterEach(() => vi.clearAllMocks());

describe('Dekanlık Paneli → Kurumsal Hesaplar', () => {
  it('başkanı, Dekanlık hesabını, rolsüz adayı ve kadro bölümü olmayan hesabı rolleriyle listeler', async () => {
    facultyAccountsApi.listAccounts.mockResolvedValue([
      head(),
      head({ id: 6, fullName: 'Deniz Dekan', isFacultyManagement: true, headOfDepartmentIds: [], homeDepartmentId: null, homeDepartmentName: null }),
      head({ id: 7, fullName: 'Can Aday', headOfDepartmentIds: [], isHeadCandidate: true }),
      head({ id: 8, fullName: 'Ece Bölümsüz', headOfDepartmentIds: [], homeDepartmentId: null, homeDepartmentName: null }),
    ]);
    departmentsApi.list.mockResolvedValue([BM, EEM]);
    renderWithClient(<InstitutionalAccountsSection />);

    const row = (name: string) => screen.getByText(new RegExp(name)).closest('tr')!;
    await screen.findByText(/Ayşe Başkan/);
    await waitFor(() => expect(within(row('Ayşe Başkan')).getByText('Bölüm Başkanı (Bilgisayar Mühendisliği)')).toBeInTheDocument());
    expect(within(row('Deniz Dekan')).getByText('Dekanlık')).toBeInTheDocument();
    expect(within(row('Can Aday')).getByText('Başkan adayı (rol verilmedi)')).toBeInTheDocument();
    expect(within(row('Ece Bölümsüz')).getByText('Rol yok')).toBeInTheDocument();
    for (const name of ['Ayşe Başkan', 'Deniz Dekan', 'Can Aday', 'Ece Bölümsüz']) {
      expect(within(row(name)).getByRole('button', { name: /Geçici Şifre/ })).toBeInTheDocument();
      expect(within(row(name)).getByRole('button', { name: 'Pasifleştir' })).toBeInTheDocument();
    }
  });

  it('rolsüz adaya geçici şifre verir', async () => {
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    facultyAccountsApi.listAccounts.mockResolvedValue([head({ id: 7, fullName: 'Can Aday', headOfDepartmentIds: [], isHeadCandidate: true })]);
    departmentsApi.list.mockResolvedValue([BM]);
    facultyAccountsApi.resetAccountPassword.mockResolvedValue({ userId: 7, temporaryPassword: 'Aday!Sifre3', expiresAt: '2026-12-17T00:00:00Z' });
    renderWithClient(<InstitutionalAccountsSection />);

    fireEvent.click(await screen.findByRole('button', { name: /Geçici Şifre/ }));
    await waitFor(() => expect(facultyAccountsApi.resetAccountPassword).toHaveBeenCalledWith(7));
    expect(await screen.findByText('Aday!Sifre3')).toBeInTheDocument();
  });

  it('kadro bölümü olmayan Dekanlık hesabını bölüm atamadan düzenler', async () => {
    const dean = head({ id: 6, fullName: 'Deniz Dekan', title: null, isFacultyManagement: true, headOfDepartmentIds: [], homeDepartmentId: null, homeDepartmentName: null });
    facultyAccountsApi.listAccounts.mockResolvedValue([dean]);
    departmentsApi.list.mockResolvedValue([BM]);
    facultyAccountsApi.updateAccount.mockResolvedValue(dean);
    renderWithClient(<InstitutionalAccountsSection />);

    fireEvent.click(await screen.findByRole('button', { name: /Düzenle/ }));
    fireEvent.change(screen.getByLabelText('Unvan'), { target: { value: 'Prof. Dr.' } });
    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() =>
      expect(facultyAccountsApi.updateAccount).toHaveBeenCalledWith(6, {
        personnelId: 'P5',
        fullName: 'Deniz Dekan',
        title: 'Prof. Dr.',
        email: 'ayse@selcuk.edu.tr',
        homeDepartmentId: null,
      })
    );
  });

  it('başkan adayına hesap açar ve başkanı olmayan bölüme atar; başkanı olan bölüm seçilemez', async () => {
    facultyAccountsApi.listAccounts.mockResolvedValue([]);
    departmentsApi.list.mockResolvedValue([BM, EEM]);
    facultyAccountsApi.createHeadCandidate.mockResolvedValue({
      user: head({ id: 7, fullName: 'Can Aday', email: 'can@selcuk.edu.tr', headOfDepartmentIds: [2] }),
      temporaryPassword: 'Gecici!Sifre1',
      temporaryPasswordExpiresAt: '2026-12-17T00:00:00Z',
    });
    renderWithClient(<InstitutionalAccountsSection />);

    fireEvent.click(await screen.findByRole('button', { name: /Başkan Adayına Hesap Aç/ }));
    fireEvent.change(screen.getByLabelText('Personel No'), { target: { value: 'P7' } });
    fireEvent.change(screen.getByLabelText('Ad Soyad'), { target: { value: 'Can Aday' } });
    fireEvent.change(screen.getByLabelText('E-posta'), { target: { value: 'can@selcuk.edu.tr' } });
    await waitFor(() => expect(screen.getAllByRole('option', { name: 'Elektrik-Elektronik Mühendisliği' }).length).toBe(2));
    fireEvent.change(screen.getByLabelText('Kadro Bölümü'), { target: { value: '2' } });

    const assign = screen.getByLabelText('Başkan olarak ata');
    expect(within(assign).getByRole('option', { name: /Bilgisayar Mühendisliği \(başkan: Ayşe Başkan\)/ })).toBeDisabled();
    fireEvent.change(assign, { target: { value: '2' } });
    fireEvent.click(screen.getByRole('button', { name: 'Hesap Aç' }));

    await waitFor(() =>
      expect(facultyAccountsApi.createHeadCandidate).toHaveBeenCalledWith({
        personnelId: 'P7',
        fullName: 'Can Aday',
        title: null,
        email: 'can@selcuk.edu.tr',
        homeDepartmentId: 2,
        headOfDepartmentId: 2,
      })
    );
    expect(await screen.findByText('Gecici!Sifre1')).toBeInTheDocument();
    expect(screen.getByText(/bölüm başkanı olarak atandı/)).toBeInTheDocument();
  });

  it('başkan hesabını pasifleştirir', async () => {
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    facultyAccountsApi.listAccounts.mockResolvedValue([head()]);
    departmentsApi.list.mockResolvedValue([BM]);
    facultyAccountsApi.deactivateAccount.mockResolvedValue(head({ isActive: false }));
    renderWithClient(<InstitutionalAccountsSection />);

    fireEvent.click(await screen.findByRole('button', { name: 'Pasifleştir' }));
    await waitFor(() => expect(facultyAccountsApi.deactivateAccount).toHaveBeenCalledWith(5));
  });

  it('onaydan sonra hesabı siler; onay verilmezse silmez', async () => {
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false);
    facultyAccountsApi.listAccounts.mockResolvedValue([head()]);
    departmentsApi.list.mockResolvedValue([BM]);
    facultyAccountsApi.deleteAccount.mockResolvedValue(undefined);
    renderWithClient(<InstitutionalAccountsSection />);

    const button = await screen.findByRole('button', { name: 'Sil' });
    fireEvent.click(button);
    expect(facultyAccountsApi.deleteAccount).not.toHaveBeenCalled();

    confirm.mockReturnValue(true);
    fireEvent.click(button);
    await waitFor(() => expect(facultyAccountsApi.deleteAccount).toHaveBeenCalledWith(5));
  });
});

describe('Dekanlık Paneli → Şifre Talepleri', () => {
  const request: PasswordResetRequestDto = {
    id: 11,
    userId: 5,
    userFullName: 'Ayşe Başkan',
    userEmail: 'ayse@selcuk.edu.tr',
    personnelId: 'P5',
    homeDepartmentId: 1,
    requestDate: '2026-12-14T08:00:00Z',
    status: 'Pending',
    processedByUserId: null,
    processedByFullName: null,
    processedAt: null,
  };

  it('başkanın talebini onaylar ve geçici şifreyi bir kez gösterir', async () => {
    facultyAccountsApi.listPasswordResets.mockResolvedValue([request]);
    facultyAccountsApi.approvePasswordReset.mockResolvedValue({
      request: { ...request, status: 'Approved' },
      temporaryPassword: 'Yeni!Sifre22',
      expiresAt: '2026-12-17T00:00:00Z',
    });
    renderWithClient(<InstitutionalPasswordResetsSection />);

    expect(facultyAccountsApi.listPasswordResets).toHaveBeenCalledWith('Pending');
    fireEvent.click(await screen.findByRole('button', { name: /Onayla ve geçici şifre üret/ }));
    await waitFor(() => expect(facultyAccountsApi.approvePasswordReset).toHaveBeenCalledWith(11));
    expect(await screen.findByText('Yeni!Sifre22')).toBeInTheDocument();
  });

  it('başkanın talebini reddeder', async () => {
    facultyAccountsApi.listPasswordResets.mockResolvedValue([request]);
    facultyAccountsApi.rejectPasswordReset.mockResolvedValue({ ...request, status: 'Rejected' });
    renderWithClient(<InstitutionalPasswordResetsSection />);

    fireEvent.click(await screen.findByRole('button', { name: 'Reddet' }));
    await waitFor(() => expect(facultyAccountsApi.rejectPasswordReset).toHaveBeenCalledWith(11));
  });
});

describe('Dekanlık Paneli → Bölüm raporu', () => {
  it('bölüm ve dönem seçilince bölüm raporu bağlantısını gösterir', async () => {
    departmentsApi.list.mockResolvedValue([BM, EEM]);
    termsApi.list.mockResolvedValue([
      { id: 3, academicYear: '2026-2027', season: 'Fall', status: 'Active', startDate: '2026-09-01', endDate: '2027-01-31', label: '2026-2027 Güz' },
    ]);
    renderWithClient(
      <MemoryRouter>
        <DepartmentReportPicker />
      </MemoryRouter>
    );

    const dept = await screen.findByLabelText('Bölüm raporu:');
    expect(screen.queryByRole('link', { name: /Bölüm raporu/ })).not.toBeInTheDocument();
    fireEvent.change(dept, { target: { value: '2' } });
    expect(screen.getByRole('link', { name: /Bölüm raporu \(PDF/ })).toHaveAttribute('href', '/reports/department/2?termId=3');
  });
});
