import React, { useState } from 'react';
import { describe, expect, it, vi, afterEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { buildNavItems, getOfferingCapabilities, nextTermStatus } from '../lib/access';
import { TemporaryPasswordModal, type TemporaryPasswordInfo } from '../components/TemporaryPasswordModal';
import { AppLayout } from '../components/AppLayout';
import { AuthProvider } from '../context/AuthContext';
import { TOKEN_STORAGE_KEY, USER_STORAGE_KEY, authApi, meApi } from '../api/client';
import type { MeProfileDto, StaffRole, TermStatus } from '../types';

const baseUser = {
  id: 10,
  personnelId: '10',
  fullName: 'Test Kullanıcı',
  email: 'test@selcuk.edu.tr',
  mustChangePassword: false,
  isFacultyManagement: false,
};

function profile(overrides: Partial<MeProfileDto> = {}): MeProfileDto {
  return {
    user: baseUser,
    isFacultyManagement: false,
    headOfDepartments: [],
    offerings: [],
    ...overrides,
  };
}

const BM = { id: 1, code: 'BM', name: 'Bilgisayar Mühendisliği' };

function assigned(offeringId: number, role: StaffRole, termStatus: TermStatus = 'Active') {
  return {
    offeringId,
    courseCode: 'BIL301',
    courseName: 'Veri Yapıları',
    termId: 2,
    academicYear: '2026-2027',
    season: 'Fall' as const,
    termStatus,
    role,
  };
}

describe('Profile göre menü görünürlüğü (buildNavItems)', () => {
  const keys = (p: MeProfileDto | null) => buildNavItems(p).map((i) => i.key);

  it('Profil yokken yalnızca Derslerim görünür', () => {
    expect(keys(null)).toEqual(['dashboard']);
  });

  it('Yalnızca ders ataması olan öğretim elemanı yönetim menülerini görmez, kendi işlem kayıtlarını görür', () => {
    expect(keys(profile({ offerings: [assigned(5, 'Assistant')] }))).toEqual(['dashboard', 'audit']);
  });

  it('Bölüm başkanı Bölüm Paneli ve Denetim Kayıtlarını görür, Dekanlık Panelini görmez', () => {
    expect(keys(profile({ headOfDepartments: [BM] }))).toEqual(['dashboard', 'department', 'audit']);
  });

  it('Dekanlık Dekanlık Panelini görür, Bölüm Panelini görmez', () => {
    expect(keys(profile({ isFacultyManagement: true }))).toEqual(['dashboard', 'faculty', 'audit']);
  });

  it('Aynı zamanda bölüm başkanı olan Dekanlık her iki paneli görür', () => {
    expect(keys(profile({ isFacultyManagement: true, headOfDepartments: [BM] }))).toEqual([
      'dashboard',
      'faculty',
      'department',
      'audit',
    ]);
  });
});

describe('Ders açılışı yetenekleri (getOfferingCapabilities)', () => {
  const offering = (termStatus: TermStatus, departmentId = 1) => ({ id: 5, departmentId, termStatus });

  it('Sorumlu, aktif dönemde sınav düzenler ve yardımcı atar', () => {
    const caps = getOfferingCapabilities(profile({ offerings: [assigned(5, 'Responsible')] }), offering('Active'));
    expect(caps.canEditExams).toBe(true);
    expect(caps.canManageAssistants).toBe(true);
    expect(caps.requiresReason).toBe(false);
    expect(caps.isReadOnly).toBe(false);
  });

  it('Yardımcı sınav düzenler ama başka yardımcı atayamaz', () => {
    const caps = getOfferingCapabilities(profile({ offerings: [assigned(5, 'Assistant')] }), offering('Active'));
    expect(caps.canEditExams).toBe(true);
    expect(caps.canManageAssistants).toBe(false);
    expect(caps.canManageResponsibles).toBe(false);
  });

  it('Kapalı dönemde yalnızca sorumlu gerekçeyle not düzeltir', () => {
    const responsible = getOfferingCapabilities(
      profile({ offerings: [assigned(5, 'Responsible', 'Closed')] }),
      offering('Closed')
    );
    expect(responsible.canEditExams).toBe(false);
    expect(responsible.canCorrectScores).toBe(true);
    expect(responsible.requiresReason).toBe(true);

    const assistant = getOfferingCapabilities(
      profile({ offerings: [assigned(5, 'Assistant', 'Closed')] }),
      offering('Closed')
    );
    expect(assistant.canEditScores).toBe(false);
  });

  it('Arşiv dönemde hiçbir yazma işlemi açık değildir', () => {
    const caps = getOfferingCapabilities(
      profile({ isFacultyManagement: true, offerings: [assigned(5, 'Responsible', 'Archived')] }),
      offering('Archived')
    );
    expect(caps.canEditScores).toBe(false);
    expect(caps.canManageAssistants).toBe(false);
    expect(caps.canManageResponsibles).toBe(false);
  });

  it('Taslak dönemde sınav girilemez ama sorumlu atanabilir', () => {
    const caps = getOfferingCapabilities(profile({ headOfDepartments: [BM] }), offering('Draft'));
    expect(caps.canEditExams).toBe(false);
    expect(caps.canManageResponsibles).toBe(true);
  });

  it('Bölüm başkanı kendi bölümünde salt okur, başka bölümde sorumlu atayamaz', () => {
    const own = getOfferingCapabilities(profile({ headOfDepartments: [BM] }), offering('Active', 1));
    expect(own.isReadOnly).toBe(true);
    expect(own.canEditExams).toBe(false);
    expect(own.canManageResponsibles).toBe(true);
    expect(own.canManageAssistants).toBe(true);

    const other = getOfferingCapabilities(profile({ headOfDepartments: [BM] }), offering('Active', 2));
    expect(other.canManageResponsibles).toBe(false);
    expect(other.canManageAssistants).toBe(false);
  });

  it('Dekanlık ders ekibini yalnızca görüntüler; sorumlu/yardımcı atayamaz', () => {
    const caps = getOfferingCapabilities(profile({ isFacultyManagement: true }), offering('Active'));
    expect(caps.isReadOnly).toBe(true);
    expect(caps.canManageResponsibles).toBe(false);
    expect(caps.canManageAssistants).toBe(false);
  });

  it('Dönem yaşam döngüsü yalnızca ileri gider', () => {
    expect(nextTermStatus('Draft')).toBe('Active');
    expect(nextTermStatus('Active')).toBe('Closed');
    expect(nextTermStatus('Closed')).toBe('Archived');
    expect(nextTermStatus('Archived')).toBeNull();
  });
});

describe('Geçici şifre modalı', () => {
  const Harness: React.FC = () => {
    const [info, setInfo] = useState<TemporaryPasswordInfo | null>({
      fullName: 'Zeynep Kaya',
      email: 'zeynep@selcuk.edu.tr',
      password: 'Xk7#mP2q@Lr9',
      expiresAt: '2026-12-11T10:00:00Z',
    });
    return <TemporaryPasswordModal info={info} onClose={() => setInfo(null)} />;
  };

  it('Şifreyi bir kez gösterir; kapatıldıktan sonra DOM’da kalmaz', () => {
    render(<Harness />);
    expect(screen.getByTestId('temporary-password')).toHaveTextContent('Xk7#mP2q@Lr9');
    expect(screen.getByText(/yalnızca şimdi/i)).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: /Şifreyi ilettim, kapat/i }));

    expect(screen.queryByTestId('temporary-password')).not.toBeInTheDocument();
    expect(screen.queryByText('Xk7#mP2q@Lr9')).not.toBeInTheDocument();
    expect(JSON.stringify(localStorage)).not.toContain('Xk7#mP2q@Lr9');
  });

  it('Kopyala butonu şifreyi panoya yazar', async () => {
    const writeText = vi.fn().mockResolvedValue(undefined);
    Object.assign(navigator, { clipboard: { writeText } });
    render(<Harness />);
    fireEvent.click(screen.getByRole('button', { name: /Kopyala/i }));
    await waitFor(() => expect(writeText).toHaveBeenCalledWith('Xk7#mP2q@Lr9'));
    expect(await screen.findByText(/Kopyalandı/i)).toBeInTheDocument();
  });
});

describe('AppLayout menüsü profile göre çizilir', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    localStorage.clear();
  });

  function renderLayout(p: MeProfileDto) {
    localStorage.setItem(TOKEN_STORAGE_KEY, 'test-token');
    localStorage.setItem(USER_STORAGE_KEY, JSON.stringify(p.user));
    vi.spyOn(authApi, 'me').mockResolvedValue(p.user);
    vi.spyOn(meApi, 'profile').mockResolvedValue(p);
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    return render(
      <QueryClientProvider client={queryClient}>
        <MemoryRouter initialEntries={['/dashboard']}>
          <AuthProvider>
            <AppLayout>
              <div>içerik</div>
            </AppLayout>
          </AuthProvider>
        </MemoryRouter>
      </QueryClientProvider>
    );
  }

  it('Dekanlık hesabında Dekanlık Paneli bağlantısı görünür, Bölüm Paneli bağlantısı görünmez', async () => {
    renderLayout(profile({ isFacultyManagement: true, user: { ...baseUser, isFacultyManagement: true } }));
    expect(await screen.findByRole('link', { name: /Dekanlık Paneli/i })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: /Bölüm Paneli/i })).not.toBeInTheDocument();
  });

  it('Bölüm başkanında Bölüm Paneli var, Dekanlık Paneli yok', async () => {
    renderLayout(profile({ headOfDepartments: [BM], offerings: [assigned(1, 'Responsible')] }));
    expect(await screen.findByRole('link', { name: /Bölüm Paneli/i })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: /Dekanlık Paneli/i })).not.toBeInTheDocument();
  });
});

describe('Varsayılan dönem seçimi (pickDefaultTerm)', () => {
  const t = (id: number, status: TermStatus, startDate: string, endDate: string) => ({ id, status, startDate, endDate });

  it('Bugünü kapsayan aktif dönemi, daha yeni bir aktif döneme tercih eder', async () => {
    const { pickDefaultTerm } = await import('../lib/access');
    const terms = [t(9, 'Active', '2100-06-01', '2100-08-31'), t(2, 'Active', '2026-09-15', '2027-01-31')];
    expect(pickDefaultTerm(terms, new Date('2026-12-08T12:00:00Z'))?.id).toBe(2);
  });

  it('Aktif dönem yoksa listedeki ilk dönemi seçer', async () => {
    const { pickDefaultTerm } = await import('../lib/access');
    expect(pickDefaultTerm([t(3, 'Draft', '2027-02-01', '2027-06-30')])?.id).toBe(3);
    expect(pickDefaultTerm([])).toBeUndefined();
  });
});
