import React from 'react';
import { describe, expect, it, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import {
  canAdvanceToStep,
  validateGradingWeights,
  calculateTermScoreAndGrade,
  extractErrorMessage,
  DEFAULT_LETTER_GRADE_RANGES,
  USER_STORAGE_KEY,
} from '../api/client';
import { AppLayout } from '../components/AppLayout';
import { SelcukLogo } from '../components/SelcukLogo';
import {
  OpticalFormSettingsPanel,
  sliceOneBased,
  DEFAULT_SAMPLE_OPTICAL_LINE,
} from '../components/OpticalFormSettingsPanel';
import { LoginPage } from '../pages/LoginPage';
import { AuthProvider } from '../context/AuthContext';

function renderWithProviders(ui: React.ReactElement, initialEntries = ['/login']) {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: { retry: false },
    },
  });
  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={initialEntries}>
        <AuthProvider>{ui}</AuthProvider>
      </MemoryRouter>
    </QueryClientProvider>
  );
}

describe('1. Stepper İlerleme Kilidi (canAdvanceToStep)', () => {
  it('Adım 1 her durumda erişilebilirdir', () => {
    expect(
      canAdvanceToStep(1, {
        currentStep: 1,
        hasStudents: false,
        hasOptical: false,
        hasAnswerKey: false,
      })
    ).toBe(true);
  });

  it('Geçersiz adım numaralarını (0 veya 6) reddeder', () => {
    const base = { currentStep: 5, hasStudents: true, hasOptical: true, hasAnswerKey: true };
    expect(canAdvanceToStep(0, base)).toBe(false);
    expect(canAdvanceToStep(6, base)).toBe(false);
    expect(canAdvanceToStep(-1, base)).toBe(false);
  });

  it('Çoktan seçmeli sınavda dosyalar yüklenmeden Adım 2 kilitlidir', () => {
    expect(
      canAdvanceToStep(2, {
        currentStep: 1,
        hasStudents: false,
        hasOptical: false,
        hasAnswerKey: false,
        evaluationType: 'MultipleChoice',
      })
    ).toBe(false);

    expect(
      canAdvanceToStep(2, {
        currentStep: 1,
        hasStudents: true,
        hasOptical: false,
        hasAnswerKey: false,
        evaluationType: 'MultipleChoice',
      })
    ).toBe(false);
  });

  it('Çoktan seçmeli sınavda hem sınıf listesi hem optik dosya yüklendiyse Adım 2 açılır', () => {
    expect(
      canAdvanceToStep(2, {
        currentStep: 1,
        hasStudents: true,
        hasOptical: true,
        hasAnswerKey: false,
        evaluationType: 'MultipleChoice',
      })
    ).toBe(true);
  });

  it('Açık uçlu sınavda optik dosya olmadan sadece sınıf listesiyle Adım 2 ve Adım 3 açılır', () => {
    expect(
      canAdvanceToStep(2, {
        currentStep: 1,
        hasStudents: true,
        hasOptical: false,
        hasAnswerKey: false,
        evaluationType: 'OpenEnded',
      })
    ).toBe(true);

    expect(
      canAdvanceToStep(3, {
        currentStep: 2,
        hasStudents: true,
        hasOptical: false,
        hasAnswerKey: false,
        evaluationType: 'OpenEnded',
      })
    ).toBe(true);
  });

  it('Cevap anahtarı girilmeden Adım 3, 4 ve 5 kilitlidir', () => {
    const state = {
      currentStep: 2,
      hasStudents: true,
      hasOptical: true,
      hasAnswerKey: false,
      evaluationType: 'MultipleChoice' as const,
    };
    expect(canAdvanceToStep(3, state)).toBe(false);
    expect(canAdvanceToStep(4, state)).toBe(false);
    expect(canAdvanceToStep(5, state)).toBe(false);
  });

  it('Cevap anahtarı girildiğinde Adım 3 açılır, Adım 3 tamamlanınca Adım 4 açılır', () => {
    expect(
      canAdvanceToStep(3, {
        currentStep: 2,
        hasStudents: true,
        hasOptical: true,
        hasAnswerKey: true,
      })
    ).toBe(true);

    expect(
      canAdvanceToStep(4, {
        currentStep: 3,
        hasStudents: true,
        hasOptical: true,
        hasAnswerKey: true,
      })
    ).toBe(true);

    expect(
      canAdvanceToStep(5, {
        currentStep: 4,
        hasStudents: true,
        hasOptical: true,
        hasAnswerKey: true,
      })
    ).toBe(true);
  });

  it('Mevcut adım (currentStep) ilerideyse önceki tüm adımlara geri dönülebilir', () => {
    const state = {
      currentStep: 5,
      hasStudents: true,
      hasOptical: true,
      hasAnswerKey: true,
    };
    expect(canAdvanceToStep(1, state)).toBe(true);
    expect(canAdvanceToStep(2, state)).toBe(true);
    expect(canAdvanceToStep(3, state)).toBe(true);
    expect(canAdvanceToStep(4, state)).toBe(true);
    expect(canAdvanceToStep(5, state)).toBe(true);
  });
});

describe('2. Harf Notu Ağırlık Toplamı (%100) Doğrulaması (validateGradingWeights)', () => {
  it.each([
    [40, 60],
    [30, 70],
    [50, 50],
    [20, 80],
    [0, 100],
  ])('Geçerli ağırlık çiftini (%i + %i = 100) kabul eder ve Bütünleme ağırlığını Final ile eşitler', (mid, fin) => {
    const res = validateGradingWeights(mid, fin);
    expect(res.isValid).toBe(true);
    expect(res.total).toBe(100);
    expect(res.makeupWeight).toBe(fin);
    expect(res.error).toBeUndefined();
  });

  it.each([
    [40, 50],
    [30, 60],
    [50, 60],
    [10, 10],
    [45, 45],
  ])('Toplamı 100 olmayan ağırlıkları (%i + %i) reddeder', (mid, fin) => {
    const res = validateGradingWeights(mid, fin);
    expect(res.isValid).toBe(false);
    expect(res.total).toBe(mid + fin);
    expect(res.error).toContain('%100 olmalıdır');
  });

  it('Negatif veya 100 üstü ağırlıkları reddeder', () => {
    expect(validateGradingWeights(-10, 110).isValid).toBe(false);
    expect(validateGradingWeights(120, -20).isValid).toBe(false);
  });
});

describe('3. Dönem Sonu Puanı, Bütünleme Kuralı ve Harf Notu Dönüşümü', () => {
  it('Bütünleme notu Final notundan yüksekse öğrenci lehine Bütünleme notunu esas alır', () => {
    const res = calculateTermScoreAndGrade(50, 40, 80, 40, 60);
    expect(res.effectiveFinalScore).toBe(80);
    expect(res.usedMakeup).toBe(true);
    // 50*0.4 + 80*0.6 = 20 + 48 = 68 -> CC
    expect(res.termScore).toBe(68);
    expect(res.letterGrade).toBe('CC');
    expect(res.status).toBe('Geçti');
  });

  it('Bütünleme notu Final notundan düşükse öğrenci lehine Final notunu korur', () => {
    const res = calculateTermScoreAndGrade(70, 75, 45, 40, 60);
    expect(res.effectiveFinalScore).toBe(75);
    expect(res.usedMakeup).toBe(false);
    // 70*0.4 + 75*0.6 = 28 + 45 = 73 -> CB
    expect(res.termScore).toBe(73);
    expect(res.letterGrade).toBe('CB');
    expect(res.status).toBe('Geçti');
  });

  it.each([
    [95, 95, 'AA', 'Geçti'],
    [90, 90, 'AA', 'Geçti'],
    [85, 88, 'BA', 'Geçti'],
    [80, 80, 'BB', 'Geçti'],
    [70, 72, 'CB', 'Geçti'],
    [60, 65, 'CC', 'Geçti'],
    [50, 55, 'DC', 'Şartlı Geçti'],
    [30, 40, 'FF', 'Kaldı'],
    [0, 0, 'FF', 'Kaldı'],
  ])(
    'Vize=%i, Final=%i için doğru harf notunu (%s) ve durumu (%s) hesaplar',
    (mid, fin, expectedGrade, expectedStatus) => {
      const res = calculateTermScoreAndGrade(mid, fin, null, 40, 60, DEFAULT_LETTER_GRADE_RANGES);
      expect(res.letterGrade).toBe(expectedGrade);
      expect(res.status).toBe(expectedStatus);
    }
  );
});

describe('4. Hata Mesajı Ayrıştırma ve UI Bileşen Render Testleri', () => {
  beforeEach(() => {
    localStorage.clear();
    vi.clearAllMocks();
  });

  it('Standart Error nesnesinden mesajı doğru çıkarır', () => {
    expect(extractErrorMessage(new Error('Özel hata mesajı'))).toBe('Özel hata mesajı');
    expect(extractErrorMessage(null, 'Varsayılan hata')).toBe('Varsayılan hata');
  });

  it('SelcukLogo bileşenini SVG olarak render eder', () => {
    const { container } = render(<SelcukLogo size={48} />);
    const svg = container.querySelector('svg');
    expect(svg).toBeInTheDocument();
    expect(svg).toHaveAttribute('width', '48');
  });

  it('LoginPage (/login) kurumsal başlıkları, e-posta/şifre alanlarını ve Giriş Yap butonunu render eder', () => {
    renderWithProviders(<LoginPage />);
    expect(screen.getAllByText(/Selçuk Üniversitesi/i).length).toBeGreaterThan(0);
    expect(screen.getAllByText(/Sınav Değerlendirme Sistemi/i).length).toBeGreaterThan(0);
    expect(screen.getByPlaceholderText(/ornek@selcuk.edu.tr/i)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Giriş Yap/i })).toBeInTheDocument();
    expect(screen.getByText(/Şifremi Unuttum/i)).toBeInTheDocument();
  });

  it('LoginPage üzerinde Şifremi Unuttum tıklandığında şifre sıfırlama modalını açar', () => {
    renderWithProviders(<LoginPage />);
    const forgotBtn = screen.getByText(/Şifremi Unuttum/i);
    fireEvent.click(forgotBtn);
    expect(screen.getByText(/Şifre Sıfırlama Talebi/i)).toBeInTheDocument();
  });

  it.each([
    [90, 'AA'],
    [89, 'BA'],
    [85, 'BA'],
    [84, 'BB'],
    [75, 'BB'],
    [74, 'CB'],
    [70, 'CB'],
    [69, 'CC'],
    [60, 'CC'],
    [59, 'DC'],
    [50, 'DC'],
    [49, 'FF'],
    [0, 'FF'],
  ])('Sınır puan %i için tam harf notu %s döndürür', (score, expectedLetter) => {
    const res = calculateTermScoreAndGrade(score, score, null, 40, 60);
    expect(res.termScore).toBe(score);
    expect(res.letterGrade).toBe(expectedLetter);
  });

  it('1-tabanlı optik satır dilimleyici (sliceOneBased) varsayılan 66 karakterlik örnek satırı doğru ayrıştırır', () => {
    expect(DEFAULT_SAMPLE_OPTICAL_LINE.length).toBe(66);
    expect(sliceOneBased(DEFAULT_SAMPLE_OPTICAL_LINE, 1, 9)).toBe('233311070');
    expect(sliceOneBased(DEFAULT_SAMPLE_OPTICAL_LINE, 10, 10)).toBe('F');
    expect(sliceOneBased(DEFAULT_SAMPLE_OPTICAL_LINE, 11, 40).trim()).toBe('HÜSEYİN GÜLCAN');
    expect(sliceOneBased(DEFAULT_SAMPLE_OPTICAL_LINE, 41, 41)).toBe('A');
    expect(sliceOneBased(DEFAULT_SAMPLE_OPTICAL_LINE, 42, 66)).toBe(
      'ABCDAABBBACBEDABCEDDAEBCD'
    );
    expect(sliceOneBased(DEFAULT_SAMPLE_OPTICAL_LINE, 42, 66).length).toBe(25);
  });

  it('OpticalFormSettingsPanel şablon haplarını, canlı önizleme cetvelini ve 5 alan kartını render eder', () => {
    renderWithProviders(<OpticalFormSettingsPanel />);
    expect(screen.getByText(/Selçuk Standart Optik Form/i)).toBeInTheDocument();
    expect(screen.queryByText(/kasıtlı hatalı form/i)).not.toBeInTheDocument();
    expect(screen.getByText(/Yeni form düzeni/i)).toBeInTheDocument();
    expect(screen.getByText(/Canlı önizleme/i)).toBeInTheDocument();
    expect(screen.getByText(/66 karakter/i)).toBeInTheDocument();
    expect(screen.getByText(/25 cevap/i)).toBeInTheDocument();
    expect(screen.getAllByText(/Öğrenci No/i).length).toBeGreaterThan(0);
    expect(screen.getAllByText(/Sınav Türü/i).length).toBeGreaterThan(0);
    expect(screen.getAllByText(/Ad Soyad/i).length).toBeGreaterThan(0);
    expect(screen.getAllByText(/Kitapçık/i).length).toBeGreaterThan(0);
    expect(screen.getAllByText(/Cevaplar/i).length).toBeGreaterThan(0);
  });

  it('Düz öğretim elemanı (ahmet@selcuk.edu.tr) için üst barda yönetim menüleri görünmez', () => {
    localStorage.setItem(
      USER_STORAGE_KEY,
      JSON.stringify({
        id: 3,
        personnelId: '20002',
        fullName: 'Ahmet Yılmaz',
        email: 'ahmet@selcuk.edu.tr',
        title: 'Dr. Öğr. Üyesi',
        mustChangePassword: false,
        isFacultyManagement: false,
      })
    );
    renderWithProviders(
      <AppLayout>
        <div>BIL202 - Nesne Yönelimli Programlama</div>
      </AppLayout>,
      ['/dashboard']
    );
    expect(screen.getAllByText(/Ahmet Yılmaz/i).length).toBeGreaterThan(0);
    expect(screen.queryByText(/Dekanlık Paneli/i)).not.toBeInTheDocument();
    expect(screen.queryByText(/Bölüm Paneli/i)).not.toBeInTheDocument();
    expect(screen.queryByText(/Admin Yönetimi/i)).not.toBeInTheDocument();
    localStorage.removeItem(USER_STORAGE_KEY);
  });
});
