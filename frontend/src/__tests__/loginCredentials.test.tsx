// src/__tests__/loginCredentials.test.tsx
import React from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type { LoginCredentialResultDto, UserDto } from '../types';

const usersApi = vi.hoisted(() => ({ credentialDelivery: vi.fn(), sendLoginCredentials: vi.fn() }));
const authApi = vi.hoisted(() => ({ changePassword: vi.fn(), setInitialPassword: vi.fn() }));
const systemAdminApi = vi.hoisted(() => ({ emailStatus: vi.fn() }));
const saveBlob = vi.hoisted(() => vi.fn());
const auth = vi.hoisted(() => ({ mustChangePassword: false, setSession: vi.fn() }));

vi.mock('../api/client', () => ({
  usersApi,
  authApi,
  extractErrorMessage: (_err: unknown, fallback = 'hata') => fallback,
}));
vi.mock('../api/systemAdmin', () => ({ systemAdminApi }));
vi.mock('../lib/download', () => ({ saveBlob }));
vi.mock('../context/AuthContext', () => ({
  useAuth: () => ({ user: { id: 3, mustChangePassword: auth.mustChangePassword }, setSession: auth.setSession }),
}));
vi.mock('../components/AppLayout', () => ({
  AppLayout: ({ children }: { children: React.ReactNode }) => <div>{children}</div>,
}));

import { buildCredentialsCsv, buildCredentialsPrintHtml } from '../lib/loginCredentials';
import { LoginCredentialsDialog } from '../components/LoginCredentialsDialog';
import { ChangePasswordPage } from '../pages/ChangePasswordPage';
import { SmtpStatusCard } from '../pages/SystemAdminPage';

const result = (over: Partial<LoginCredentialResultDto>): LoginCredentialResultDto => ({
  userId: 1,
  fullName: 'Şükrü Çağlayan',
  email: 'sukru@selcuk.edu.tr',
  status: 'InList',
  reason: null,
  temporaryPassword: 'Ab3!xyzQ9wer',
  expiresAt: '2026-12-16T09:00:00Z',
  ...over,
});

const staff = (id: number, fullName: string): UserDto => ({
  id,
  personnelId: `P${id}`,
  fullName,
  email: `u${id}@selcuk.edu.tr`,
  isActive: true,
  mustChangePassword: true,
  createdAt: '2026-01-01T00:00:00Z',
  isFacultyManagement: false,
  headOfDepartmentIds: [],
  isHeadCandidate: false,
});

const withClient = (node: React.ReactNode) =>
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <MemoryRouter>{node}</MemoryRouter>
    </QueryClientProvider>
  );

afterEach(() => {
  vi.clearAllMocks();
  auth.mustChangePassword = false;
});

describe('Giriş bilgisi listesi (CSV / PDF)', () => {
  it('CSV: BOM, ";" ayraç, Türkçe karakterler; yalnızca listedeki şifreler, özel karakterler tırnaklı', () => {
    const csv = buildCredentialsCsv([
      result({}),
      result({ userId: 2, fullName: 'Ayşe; Öz', reason: 'E-posta "gönderilemedi"' }),
      result({ userId: 3, fullName: 'E-postayla Giden', status: 'Emailed', temporaryPassword: null }),
    ]);

    expect(csv.charCodeAt(0)).toBe(0xfeff);
    const lines = csv.slice(1).trim().split('\r\n');
    expect(lines[0]).toBe('Ad Soyad;E-posta;Tek kullanımlık şifre;Son geçerlilik;Not');
    expect(lines).toHaveLength(3);
    expect(lines[1].startsWith('Şükrü Çağlayan;sukru@selcuk.edu.tr;Ab3!xyzQ9wer;')).toBe(true);
    expect(lines[2]).toContain('"Ayşe; Öz"');
    expect(lines[2]).toContain('"E-posta ""gönderilemedi"""');
    expect(csv).not.toContain('E-postayla Giden');
  });

  it('yazdırma sayfası HTML kaçışı yapar', () => {
    const html = buildCredentialsPrintHtml([result({ fullName: '<script>x</script>' })], 'Bilgisayar');
    expect(html).toContain('&lt;script&gt;');
    expect(html).not.toContain('<script>x');
  });
});

describe('Giriş bilgisi gönder penceresi', () => {
  it('e-posta modunda uyarıyı gösterir ve seçilenleri gönderir', async () => {
    usersApi.credentialDelivery.mockResolvedValue({ emailEnabled: true, validHours: 48 });
    usersApi.sendLoginCredentials.mockResolvedValue({
      emailEnabled: true,
      emailed: 2,
      listed: 0,
      skipped: 0,
      results: [result({ status: 'Emailed', temporaryPassword: null }), result({ userId: 2, fullName: 'Can', status: 'Emailed', temporaryPassword: null })],
    });
    const onSent = vi.fn();
    withClient(<LoginCredentialsDialog users={[staff(1, 'A'), staff(2, 'B')]} onClose={vi.fn()} onSent={onSent} />);

    expect(await screen.findByText(/kayıtlı e-posta adreslerine gönderilecek/)).toBeInTheDocument();
    expect(screen.getByText(/mevcut şifreleri geçersiz olur/)).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Gönder' }));

    await waitFor(() => expect(usersApi.sendLoginCredentials).toHaveBeenCalledWith([1, 2]));
    expect(await screen.findByRole('status')).toHaveTextContent('2 kişiye e-postayla gönderildi, 0 kişi listede');
    expect(screen.queryByRole('button', { name: /CSV indir/ })).not.toBeInTheDocument();
    expect(onSent).toHaveBeenCalled();
  });

  it('SMTP yokken şifreleri listede gösterir ve CSV indirtir', async () => {
    usersApi.credentialDelivery.mockResolvedValue({ emailEnabled: false, validHours: 48 });
    usersApi.sendLoginCredentials.mockResolvedValue({ emailEnabled: false, emailed: 0, listed: 1, skipped: 0, results: [result({})] });
    withClient(<LoginCredentialsDialog users={[staff(1, 'A')]} onClose={vi.fn()} onSent={vi.fn()} />);

    expect(await screen.findByText(/E-posta \(SMTP\) yapılandırılmamış/)).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Gönder' }));

    expect(await screen.findByText('Ab3!xyzQ9wer')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /CSV indir/ }));
    expect(saveBlob).toHaveBeenCalledWith(expect.any(Blob), expect.stringMatching(/^giris-bilgileri-.*\.csv$/));
  });
});

describe('Şifre değiştirme ekranı', () => {
  it('zorunlu değişimde mevcut şifre sorulmaz ve yeni uç nokta çağrılır', async () => {
    auth.mustChangePassword = true;
    authApi.setInitialPassword.mockResolvedValue({ token: 't', expiresAt: '', mustChangePassword: false, user: {} });
    withClient(<ChangePasswordPage />);

    expect(screen.queryByLabelText('Mevcut Şifre')).not.toBeInTheDocument();
    fireEvent.change(screen.getByLabelText('Yeni Şifre'), { target: { value: 'YeniSifre2026' } });
    fireEvent.change(screen.getByLabelText('Yeni Şifre (Tekrar)'), { target: { value: 'YeniSifre2026' } });
    fireEvent.click(screen.getByRole('button', { name: 'Şifreyi Güncelle' }));

    await waitFor(() => expect(authApi.setInitialPassword).toHaveBeenCalledWith('YeniSifre2026', 'YeniSifre2026'));
    expect(authApi.changePassword).not.toHaveBeenCalled();
  });

  it('normal değişimde mevcut şifre sorulmaya devam eder', async () => {
    authApi.changePassword.mockResolvedValue({ token: 't', expiresAt: '', mustChangePassword: false, user: {} });
    withClient(<ChangePasswordPage />);

    fireEvent.change(screen.getByLabelText('Mevcut Şifre'), { target: { value: 'EskiSifre2026' } });
    fireEvent.change(screen.getByLabelText('Yeni Şifre'), { target: { value: 'YeniSifre2026' } });
    fireEvent.change(screen.getByLabelText('Yeni Şifre (Tekrar)'), { target: { value: 'YeniSifre2026' } });
    fireEvent.click(screen.getByRole('button', { name: 'Şifreyi Güncelle' }));

    await waitFor(() => expect(authApi.changePassword).toHaveBeenCalledWith('EskiSifre2026', 'YeniSifre2026', 'YeniSifre2026'));
    expect(authApi.setInitialPassword).not.toHaveBeenCalled();
  });
});

describe('Sistem Admini → SMTP durumu', () => {
  it('yapılandırılmamışsa liste moduna düşüleceğini söyler', async () => {
    systemAdminApi.emailStatus.mockResolvedValue({ configured: false, port: 587, enableSsl: true, loginUrlSet: false });
    withClient(<SmtpStatusCard />);
    expect(await screen.findByText('Yapılandırılmamış')).toBeInTheDocument();
    expect(screen.getByText(/indirilecek şifre listesi üretir/)).toBeInTheDocument();
  });

  it('yapılandırılmışsa sunucu ve göndereni gösterir', async () => {
    systemAdminApi.emailStatus.mockResolvedValue({
      configured: true, host: 'smtp.selcuk.edu.tr', port: 587, from: 'sds@selcuk.edu.tr', enableSsl: true, loginUrlSet: true,
    });
    withClient(<SmtpStatusCard />);
    expect(await screen.findByText('smtp.selcuk.edu.tr:587')).toBeInTheDocument();
    expect(screen.getByText('sds@selcuk.edu.tr')).toBeInTheDocument();
  });
});
