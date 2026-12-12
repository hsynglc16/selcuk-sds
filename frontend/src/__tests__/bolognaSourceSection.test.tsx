// src/__tests__/bolognaSourceSection.test.tsx
import React from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type { BolognaSourceDto, BolognaSourceTestDto } from '../api/systemAdmin';

const api = vi.hoisted(() => ({
  bolognaSettings: vi.fn(),
  updateBolognaSettings: vi.fn(),
  testBologna: vi.fn(),
}));

vi.mock('../api/systemAdmin', async (importOriginal) => {
  const real = await importOriginal<typeof import('../api/systemAdmin')>();
  return { ...real, systemAdminApi: { ...real.systemAdminApi, ...api } };
});
vi.mock('../api/client', () => ({
  extractErrorMessage: (err: unknown, fallback = 'hata') =>
    (err as { response?: { data?: { message?: string } } })?.response?.data?.message ?? fallback,
}));
vi.mock('../api/ai', () => ({ aiApi: {} }));
vi.mock('../components/AppLayout', () => ({
  AppLayout: ({ children }: { children: React.ReactNode }) => <div>{children}</div>,
}));
vi.mock('../context/AuthContext', () => ({ useAuth: () => ({ user: { id: 1 } }) }));

import { BolognaSourceSection } from '../pages/SystemAdminPage';

const settings = (over: Partial<BolognaSourceDto> = {}): BolognaSourceDto => ({
  baseUrl: 'https://bolognayeni.selcuk.edu.tr',
  defaultBaseUrl: 'https://bolognayeni.selcuk.edu.tr',
  isDefault: true,
  updatedAt: null,
  updatedBy: null,
  ...over,
});
const testResult = (over: Partial<BolognaSourceTestDto> = {}): BolognaSourceTestDto => ({
  success: true,
  message: 'Bağlantı başarılı: teknoloji_fakultesi-bilgisayar_muhendisligi programında 118 ders okundu.',
  baseUrl: 'https://bologna2.selcuk.edu.tr',
  programId: 'teknoloji_fakultesi-bilgisayar_muhendisligi',
  courseCount: 118,
  ...over,
});

const renderSection = () =>
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <BolognaSourceSection />
    </QueryClientProvider>
  );

const typeAddress = async (value: string) => {
  const input = await screen.findByLabelText('Bologna site adresi');
  await waitFor(() => expect(input).toHaveValue('https://bolognayeni.selcuk.edu.tr'));
  fireEvent.change(input, { target: { value } });
};

afterEach(() => vi.clearAllMocks());

describe('Bologna Kaynağı (System Admin)', () => {
  it('shows the current address and explains that a layout change still needs a software update', async () => {
    api.bolognaSettings.mockResolvedValue(settings());
    renderSection();
    expect(await screen.findByText('(varsayılan)')).toBeInTheDocument();
    expect(screen.getByText(/sayfa yapısı .* değişirse/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Kaydet' })).toBeDisabled();
  });

  it('tests the new address before saving and saves when the test passes', async () => {
    api.bolognaSettings.mockResolvedValue(settings());
    api.testBologna.mockResolvedValue(testResult());
    api.updateBolognaSettings.mockResolvedValue(settings({ baseUrl: 'https://bologna2.selcuk.edu.tr', isDefault: false }));
    renderSection();
    await typeAddress('https://bologna2.selcuk.edu.tr/');

    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => expect(api.updateBolognaSettings).toHaveBeenCalledWith('https://bologna2.selcuk.edu.tr/'));
    expect(api.testBologna).toHaveBeenCalledWith({ baseUrl: 'https://bologna2.selcuk.edu.tr/' });
    expect(await screen.findByText(/Bologna adresi kaydedildi/)).toBeInTheDocument();
  });

  it('warns and asks for confirmation when the connection test fails', async () => {
    api.bolognaSettings.mockResolvedValue(settings());
    api.testBologna.mockResolvedValue(testResult({ success: false, message: 'Adrese ulaşılamadı (zaman aşımı).', courseCount: null }));
    api.updateBolognaSettings.mockResolvedValue(settings({ baseUrl: 'https://bologna2.selcuk.edu.tr', isDefault: false }));
    renderSection();
    await typeAddress('https://bologna2.selcuk.edu.tr');

    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect(await screen.findByText('Bağlantı testi başarısız.')).toBeInTheDocument();
    expect(api.updateBolognaSettings).not.toHaveBeenCalled();

    fireEvent.click(screen.getByRole('button', { name: 'Yine de Kaydet' }));
    await waitFor(() => expect(api.updateBolognaSettings).toHaveBeenCalledWith('https://bologna2.selcuk.edu.tr'));
  });

  it('shows the server validation message for an invalid address', async () => {
    api.bolognaSettings.mockResolvedValue(settings());
    api.testBologna.mockRejectedValue({ response: { data: { message: 'Geçerli bir http(s) adresi girin.' } } });
    renderSection();
    await typeAddress('ftp://x');

    fireEvent.click(screen.getByRole('button', { name: 'Kaydet' }));

    expect((await screen.findAllByText(/Geçerli bir http\(s\) adresi girin/)).length).toBeGreaterThan(0);
    expect(screen.queryByRole('button', { name: 'Yine de Kaydet' })).not.toBeInTheDocument();
    expect(api.updateBolognaSettings).not.toHaveBeenCalled();
  });

  it('returns to the default address', async () => {
    api.bolognaSettings.mockResolvedValue(settings({ baseUrl: 'https://bologna2.selcuk.edu.tr', isDefault: false }));
    api.updateBolognaSettings.mockResolvedValue(settings());
    renderSection();
    fireEvent.click(await screen.findByRole('button', { name: 'Varsayılana Dön' }));
    await waitFor(() => expect(api.updateBolognaSettings).toHaveBeenCalledWith(''));
  });
});
