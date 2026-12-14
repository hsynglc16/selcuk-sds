// src/__tests__/onboardingTour.test.tsx
import React from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes, useNavigate } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { AuthProvider, useAuth } from '../context/AuthContext';
import { TourProvider } from '../components/OnboardingTour';
import { AppLayout } from '../components/AppLayout';
import { HelpTip } from '../components/HelpTip';
import { TOKEN_STORAGE_KEY, USER_STORAGE_KEY, authApi, meApi } from '../api/client';
import { TOUR_GAP, buildTourSteps, placeTourPopover, shouldAutoOpenTour, tourSessionKey } from '../lib/tour';
import type { MeProfileDto, StaffRole, UserInfoDto } from '../types';

const BM = { id: 1, code: 'BM', name: 'Bilgisayar Mühendisliği' };

const baseUser: UserInfoDto = {
  id: 10,
  personnelId: '10',
  fullName: 'Test Kullanıcı',
  email: 'test@selcuk.edu.tr',
  mustChangePassword: false,
  isFacultyManagement: false,
  onboardingTourHidden: false,
};

const offering = (role: StaffRole) => ({
  offeringId: role === 'Responsible' ? 1 : 2,
  courseCode: 'BIL301',
  courseName: 'Veri Yapıları',
  termId: 2,
  academicYear: '2026-2027',
  season: 'Fall' as const,
  termStatus: 'Active' as const,
  role,
});

const profile = (over: Partial<MeProfileDto> = {}, user: Partial<UserInfoDto> = {}): MeProfileDto => ({
  user: { ...baseUser, ...user },
  isFacultyManagement: false,
  headOfDepartments: [],
  offerings: [],
  ...over,
});

const ids = (p: MeProfileDto) => buildTourSteps(p).map((s) => s.id);

afterEach(() => {
  vi.restoreAllMocks();
  localStorage.clear();
  sessionStorage.clear();
});

describe('buildTourSteps: role göre adımlar', () => {
  it('Dekanlık Dekanlık Paneli adımlarını görür, Bölüm Paneli adımını görmez', () => {
    const steps = ids(profile({ isFacultyManagement: true }));
    expect(steps).toEqual(expect.arrayContaining(['welcome', 'faculty-panel', 'faculty-accounts', 'audit', 'finish']));
    expect(steps).not.toContain('department-panel');
    expect(steps).not.toContain('exam-wizard');
  });

  it('Bölüm başkanı Bölüm Paneli ve ders açılışı adımlarını görür', () => {
    const steps = ids(profile({ headOfDepartments: [BM] }));
    expect(steps).toEqual(expect.arrayContaining(['department-panel', 'department-offerings']));
    expect(steps).not.toContain('faculty-panel');
  });

  it('Sorumlu öğretim elemanı sınav girişi ve rapor adımlarını görür', () => {
    const steps = ids(profile({ offerings: [offering('Responsible')] }));
    expect(steps).toEqual(expect.arrayContaining(['courses', 'exam-wizard', 'responsible']));
    expect(steps).not.toContain('assistant');
  });

  it('Yardımcı rapor gönderme adımını değil, yardımcı adımını görür', () => {
    const p = profile({ offerings: [offering('Assistant')] });
    const steps = ids(p);
    expect(steps).toEqual(expect.arrayContaining(['exam-wizard', 'assistant']));
    expect(steps).not.toContain('responsible');
    const audit = buildTourSteps(p).find((s) => s.id === 'audit')!;
    expect(audit.lines[0]).toBe('Kendi işlemlerinizi görürsünüz.');
  });

  it('Yalnızca Sistem Admini olan hesap Derslerim adımını görmez', () => {
    const steps = ids(profile({}, { isSystemAdmin: true }));
    expect(steps).toContain('system-admin');
    expect(steps).not.toContain('courses');
  });

  it('Birden çok rolü olan kişi her rolün adımlarını ve görünüm anahtarını görür', () => {
    const steps = ids(profile({ headOfDepartments: [BM], offerings: [offering('Responsible')] }));
    expect(steps).toEqual(expect.arrayContaining(['department-panel', 'view-switch', 'exam-wizard', 'responsible']));
  });
});

describe('shouldAutoOpenTour', () => {
  it('yalnızca tercihi açıkça false olan, şifresi hazır, profili yüklü kullanıcıda açılır', () => {
    expect(shouldAutoOpenTour(baseUser, true)).toBe(true);
    expect(shouldAutoOpenTour(baseUser, false)).toBe(false);
    expect(shouldAutoOpenTour({ ...baseUser, mustChangePassword: true }, true)).toBe(false);
    expect(shouldAutoOpenTour({ ...baseUser, onboardingTourHidden: true }, true)).toBe(false);
    expect(shouldAutoOpenTour({ ...baseUser, onboardingTourHidden: undefined }, true)).toBe(false);
    sessionStorage.setItem(tourSessionKey(baseUser.id), '1');
    expect(shouldAutoOpenTour(baseUser, true)).toBe(false);
  });
});

/** Page that can navigate to another route, to check the tour does not reopen on navigation. */
const Page: React.FC<{ name: string; to: string }> = ({ name, to }) => {
  const navigate = useNavigate();
  const { user, setSession } = useAuth();
  return (
    <AppLayout>
      <div>{name}</div>
      <button type="button" onClick={() => navigate(to)}>
        Sayfaya git
      </button>
      <button
        type="button"
        onClick={() => user && setSession({ token: 'new-token', expiresAt: '2027-01-01T00:00:00Z', mustChangePassword: false, user })}
      >
        Yeniden giriş
      </button>
    </AppLayout>
  );
};

function renderApp(p: MeProfileDto) {
  localStorage.setItem(TOKEN_STORAGE_KEY, 'test-token');
  localStorage.setItem(USER_STORAGE_KEY, JSON.stringify(p.user));
  const me = vi.spyOn(authApi, 'me').mockResolvedValue(p.user);
  vi.spyOn(meApi, 'profile').mockResolvedValue(p);
  const save = vi
    .spyOn(meApi, 'updateOnboardingTour')
    .mockImplementation(async (hidden) => ({ ...p.user, onboardingTourHidden: hidden }));
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={['/a']}>
        <AuthProvider>
          <TourProvider>
            <Routes>
              <Route path="/a" element={<Page name="Sayfa A" to="/b" />} />
              <Route path="/b" element={<Page name="Sayfa B" to="/a" />} />
            </Routes>
          </TourProvider>
        </AuthProvider>
      </MemoryRouter>
    </QueryClientProvider>
  );
  return { save, me };
}

const goToLastStep = () => {
  while (screen.queryByRole('button', { name: 'İleri' })) {
    fireEvent.click(screen.getByRole('button', { name: 'İleri' }));
  }
};

describe('İlk giriş turu', () => {
  it('ilk girişte kendiliğinden açılır', async () => {
    renderApp(profile({ offerings: [offering('Responsible')] }));
    expect(await screen.findByRole('dialog', { name: /hoş geldiniz/ })).toBeInTheDocument();
    expect(screen.getByText(/Adım 1 \//)).toBeInTheDocument();
  });

  it('“Bir daha gösterme” seçildiyse açılmaz', async () => {
    renderApp(profile({}, { onboardingTourHidden: true }));
    expect(await screen.findByText('Sayfa A')).toBeInTheDocument();
    await waitFor(() => expect(meApi.profile).toHaveBeenCalled());
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('kutu işaretlenmeden kapatılırsa hiçbir şey kaydetmez ve sayfa değişince yeniden açılmaz', async () => {
    const { save } = renderApp(profile());
    fireEvent.click(await screen.findByRole('button', { name: 'Turu kapat' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(save).not.toHaveBeenCalled();
    expect(sessionStorage.getItem(tourSessionKey(baseUser.id))).toBe('1');

    fireEvent.click(screen.getByRole('button', { name: 'Sayfaya git' }));
    expect(await screen.findByText('Sayfa B')).toBeInTheDocument();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('kutu işaretlenmeden kapatılan tur bir sonraki girişte yeniden açılır', async () => {
    renderApp(profile());
    fireEvent.click(await screen.findByRole('button', { name: 'Turu kapat' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());

    fireEvent.click(screen.getByRole('button', { name: 'Yeniden giriş' }));
    expect(await screen.findByRole('dialog', { name: /hoş geldiniz/ })).toBeInTheDocument();
  });

  it('Esc turu kapatır', async () => {
    renderApp(profile());
    fireEvent.keyDown(await screen.findByRole('dialog'), { key: 'Escape' });
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  });

  it('“Bir daha gösterme” işaretlenip bitirilirse tercih backend’e kaydedilir', async () => {
    const { save, me } = renderApp(profile({ isFacultyManagement: true }, { isFacultyManagement: true }));
    await screen.findByRole('dialog');
    goToLastStep();
    expect(screen.getByRole('heading', { name: 'Tur bitti' })).toBeInTheDocument();

    fireEvent.click(screen.getByRole('checkbox', { name: 'Bir daha gösterme' }));
    const callsBefore = me.mock.calls.length;
    fireEvent.click(screen.getByRole('button', { name: 'Bitir' }));

    await waitFor(() => expect(save).toHaveBeenCalledWith(true));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(me.mock.calls.length).toBeGreaterThan(callsBefore);
  });

  it('“Turu tekrar başlat” turu yeniden açar; kayıtlı tercih işaretli gelir ve kaldırılabilir', async () => {
    const { save } = renderApp(profile({}, { onboardingTourHidden: true }));
    await screen.findByText('Sayfa A');
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: /Test Kullanıcı/ }));
    fireEvent.click(screen.getByRole('button', { name: 'Turu tekrar başlat' }));

    expect(await screen.findByRole('dialog')).toBeInTheDocument();
    const box = screen.getByRole('checkbox', { name: 'Bir daha gösterme' });
    expect(box).toBeChecked();
    fireEvent.click(box);
    fireEvent.click(screen.getByRole('button', { name: 'Turu kapat' }));
    await waitFor(() => expect(save).toHaveBeenCalledWith(false));
  });

  it('kayıt başarısız olursa tur açık kalır ve hata gösterilir', async () => {
    const { save } = renderApp(profile());
    save.mockRejectedValueOnce(new Error('ağ hatası'));
    await screen.findByRole('dialog');
    fireEvent.click(screen.getByRole('checkbox', { name: 'Bir daha gösterme' }));
    fireEvent.click(screen.getByRole('button', { name: 'Turu kapat' }));

    expect(await screen.findByRole('alert')).toBeInTheDocument();
    expect(screen.getByRole('dialog')).toBeInTheDocument();
  });
});

describe('HelpTip (?)', () => {
  it('basınca açıklamayı gösterir, Esc ile kapanır', () => {
    render(<HelpTip text="Bu ekranda dönem açılır." />);
    expect(screen.queryByText('Bu ekranda dönem açılır.')).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Yardım' }));
    expect(screen.getByRole('note')).toHaveTextContent('Bu ekranda dönem açılır.');

    fireEvent.keyDown(document, { key: 'Escape' });
    expect(screen.queryByRole('note')).not.toBeInTheDocument();
  });
});

describe('placeTourPopover: kutucuk hedefin altında', () => {
  const rect = (left: number, width: number) => ({ top: 10, bottom: 50, left, width, height: 40 });

  it('hedefin hemen altına, ortasına hizalı yerleşir; ok hedefin ortasını gösterir', () => {
    expect(placeTourPopover(rect(400, 100), 1400, 512)).toEqual({ top: 50 + TOUR_GAP, left: 194, width: 512, arrowLeft: 256 });
  });

  it('pencere kenarından taşmaz, ok yine hedefi gösterir', () => {
    const p = placeTourPopover(rect(1300, 80), 1400, 512)!;
    expect(p.left + p.width).toBe(1400 - 8);
    expect(p.left + p.arrowLeft).toBe(1340);
  });

  it('görünmeyen hedefte null döner (tur ortada açılır)', () => {
    expect(placeTourPopover(rect(0, 0), 1400, 512)).toBeNull();
    expect(placeTourPopover(null, 1400, 512)).toBeNull();
  });

  it('Dekanlık adımları Dekanlık Paneli düğmesini, son adım kullanıcı menüsünü hedefler', () => {
    const steps = buildTourSteps(profile({ isFacultyManagement: true }));
    expect(steps.find((s) => s.id === 'welcome')!.target).toBeUndefined();
    expect(steps.find((s) => s.id === 'faculty-panel')!.target).toBe('nav-faculty');
    expect(steps.find((s) => s.id === 'faculty-accounts')!.target).toBe('nav-faculty');
    expect(steps.find((s) => s.id === 'audit')!.target).toBe('nav-audit');
    expect(steps.find((s) => s.id === 'finish')!.target).toBe('user-menu');
  });
});

describe('Tur kutucuğu ekranda', () => {
  it('Dekanlık Paneli adımı Dekanlık Paneli düğmesinin altında, onu gösteren okla açılır', async () => {
    const zero = { top: 0, bottom: 0, left: 0, right: 0, width: 0, height: 0, x: 0, y: 0, toJSON: () => ({}) };
    vi.spyOn(Element.prototype, 'getBoundingClientRect').mockImplementation(function (this: Element) {
      if (this.getAttribute('data-tour') === 'nav-faculty') {
        return { ...zero, top: 10, bottom: 50, left: 600, right: 740, width: 140, height: 40, x: 600, y: 10 } as DOMRect;
      }
      return zero as DOMRect;
    });
    renderApp(profile({ isFacultyManagement: true }, { isFacultyManagement: true }));

    const welcome = await screen.findByRole('dialog', { name: /hoş geldiniz/ });
    expect(welcome).toHaveAttribute('data-placement', 'center');
    expect(screen.queryByTestId('tour-arrow')).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'İleri' }));
    const dialog = await screen.findByRole('dialog', { name: 'Dekanlık Paneli' });
    await waitFor(() => expect(dialog).toHaveAttribute('data-placement', 'below-target'));
    const left = 670 - Math.min(512, window.innerWidth - 16) / 2;
    expect(dialog.style.top).toBe(`${50 + TOUR_GAP}px`);
    expect(parseFloat(dialog.style.left)).toBeCloseTo(Math.min(Math.max(left, 8), window.innerWidth - Math.min(512, window.innerWidth - 16) - 8));
    const arrow = screen.getByTestId('tour-arrow');
    expect(parseFloat(dialog.style.left) + parseFloat(arrow.style.left) + 7).toBeCloseTo(670);
    expect(screen.getByTestId('tour-spotlight').style.left).toBe('596px');
  });
});
