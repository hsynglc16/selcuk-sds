// src/__tests__/examAnalysisPage.test.tsx
import React from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';

const examsApi = vi.hoisted(() => ({ getAnalysis: vi.fn(), get: vi.fn(), exportExcel: vi.fn() }));
const offeringsApi = vi.hoisted(() => ({ get: vi.fn() }));

vi.mock('../api/client', () => ({
  examsApi,
  offeringsApi,
  extractErrorMessage: (err: unknown, fallback = 'hata') =>
    (err as { response?: { data?: { detail?: string } } })?.response?.data?.detail ?? fallback,
}));
vi.mock('../components/AppLayout', () => ({
  AppLayout: ({ children }: { children: React.ReactNode }) => <div>{children}</div>,
}));
vi.mock('../components/ai/ImprovementSuggestionsPanel', () => ({ ImprovementSuggestionsPanel: () => null }));

import { ExamAnalysisPage } from '../pages/ExamAnalysisPage';

afterEach(() => vi.clearAllMocks());

describe('Sınav Başarı Analiz Raporu', () => {
  it('shows why the analysis cannot be opened instead of loading forever', async () => {
    examsApi.getAnalysis.mockRejectedValue({
      response: { status: 403, data: { detail: 'Bu rapor öğretim elemanı tarafından henüz Bölüm Başkanlığına gönderilmedi; taslak raporlar görüntülenemez.' } },
    });
    examsApi.get.mockResolvedValue(undefined);
    offeringsApi.get.mockResolvedValue(undefined);

    render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <MemoryRouter initialEntries={['/offerings/22/exams/3/analysis']}>
          <Routes>
            <Route path="/offerings/:offeringId/exams/:examId/analysis" element={<ExamAnalysisPage />} />
          </Routes>
        </MemoryRouter>
      </QueryClientProvider>
    );

    expect(await screen.findByRole('alert')).toHaveTextContent('henüz Bölüm Başkanlığına gönderilmedi');
    expect(screen.queryByText('Analiz raporu hazırlanıyor...')).not.toBeInTheDocument();
  });
});
