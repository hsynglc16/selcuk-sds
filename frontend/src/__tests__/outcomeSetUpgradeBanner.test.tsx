// src/__tests__/outcomeSetUpgradeBanner.test.tsx
import { afterEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type { TermStatus } from '../types';

const api = vi.hoisted(() => ({
  upgradeOutcomeSet: vi.fn(),
  listOutcomeSets: vi.fn(),
}));

vi.mock('../api/client', () => ({
  offeringsApi: { upgradeOutcomeSet: api.upgradeOutcomeSet },
  catalogCoursesApi: { listOutcomeSets: api.listOutcomeSets },
  // Pass the server message through so tests can assert it.
  extractErrorMessage: (err: unknown, fallback = 'hata') =>
    (err as { response?: { data?: { message?: string } } })?.response?.data?.message ?? fallback,
}));

import { OutcomeSetUpgradeBanner } from '../components/OutcomeSetUpgradeBanner';

afterEach(() => {
  vi.clearAllMocks();
});

describe('Sürüm bandı görünürlüğü (OutcomeSetUpgradeBanner)', () => {
  const offering: { id: number; courseId: number; termStatus: TermStatus; outcomeSetVersionNo: number | null; latestOutcomeSetVersionNo: number } = {
    id: 5,
    courseId: 7,
    termStatus: 'Active',
    outcomeSetVersionNo: 1,
    latestOutcomeSetVersionNo: 2,
  };
  const newClient = () => new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const renderBanner = (canUpgrade: boolean, o = offering, client = newClient()) =>
    render(
      <QueryClientProvider client={client}>
        <OutcomeSetUpgradeBanner offering={o} canUpgrade={canUpgrade} />
      </QueryClientProvider>
    );

  it('Yetkili kullanıcı Aktif dönemde bandı ve düğmeleri görür', () => {
    renderBanner(true);
    expect(screen.getByText(/Öğrenme çıktıları güncellendi \(v1 → v2\)/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Yeni sürüme geç' })).toBeInTheDocument();
  });

  it('Yetkisi olmayan (yardımcı) bandı görmez', () => {
    const { container } = renderBanner(false);
    expect(container).toBeEmptyDOMElement();
  });

  it('Kapalı dönemde bant görünmez', () => {
    const { container } = renderBanner(true, { ...offering, termStatus: 'Closed' });
    expect(container).toBeEmptyDOMElement();
  });

  it('Yeni sürüm yoksa bant görünmez', () => {
    const { container } = renderBanner(true, { ...offering, latestOutcomeSetVersionNo: 1 });
    expect(container).toBeEmptyDOMElement();
  });

  it('Farkı gör, eklenen ve kaldırılan çıktıları ekran okuyucu önekleriyle gösterir', async () => {
    api.listOutcomeSets.mockResolvedValue([
      { id: 1, courseId: 7, versionNo: 1, source: 'Bologna', createdAt: '', outcomes: [{ description: 'Eski çıktı' }, { description: 'Ortak' }] },
      { id: 2, courseId: 7, versionNo: 2, source: 'Bologna', createdAt: '', outcomes: [{ description: 'Ortak' }, { description: 'Yeni çıktı' }] },
    ]);
    renderBanner(true);
    const toggle = screen.getByRole('button', { name: 'Farkı gör' });
    expect(toggle).toHaveAttribute('aria-expanded', 'false');
    fireEvent.click(toggle);
    expect(screen.getByRole('button', { name: 'Farkı gizle' })).toHaveAttribute('aria-expanded', 'true');
    expect(await screen.findByText('Yeni çıktı')).toBeInTheDocument();
    expect(api.listOutcomeSets).toHaveBeenCalledWith(7);

    const added = screen.getByText('Yeni çıktı').closest('li')!;
    expect(added).toHaveAttribute('data-status', 'added');
    expect(added).toHaveTextContent('Eklendi: Yeni çıktı');
    const removed = screen.getByText('Eski çıktı').closest('li')!;
    expect(removed).toHaveAttribute('data-status', 'removed');
    expect(removed).toHaveTextContent('Kaldırıldı: Eski çıktı');

    const controls = screen.getByRole('button', { name: 'Farkı gizle' }).getAttribute('aria-controls');
    expect(controls).toBeTruthy();
    expect(document.getElementById(controls!)).toContainElement(added);
  });

  it('Onaylanınca yeni sürüme geçer ve ilgili sorguları yeniler', async () => {
    api.upgradeOutcomeSet.mockResolvedValue({ offeringId: 5, outcomeSetId: 2, versionNo: 2 });
    const client = newClient();
    const invalidate = vi.spyOn(client, 'invalidateQueries');
    renderBanner(true, offering, client);

    fireEvent.click(screen.getByRole('button', { name: 'Yeni sürüme geç' }));
    expect(api.upgradeOutcomeSet).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole('button', { name: 'Onayla ve geç' }));

    await waitFor(() => expect(api.upgradeOutcomeSet).toHaveBeenCalledWith(5));
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Onayla ve geç' })).not.toBeInTheDocument());
    const keys = invalidate.mock.calls.map((c) => JSON.stringify(c[0]?.queryKey));
    expect(keys).toEqual(
      expect.arrayContaining([
        JSON.stringify(['offering', 5]),
        JSON.stringify(['offerings']),
        JSON.stringify(['exam-outcomes']),
        JSON.stringify(['offering-exams', 5]),
      ])
    );
  });

  it('Sunucu 409 dönerse sunucu mesajını gösterir', async () => {
    api.upgradeOutcomeSet.mockRejectedValue({
      response: { status: 409, data: { message: 'Bu açılış zaten en yeni çıktı sürümünü kullanıyor.' } },
    });
    renderBanner(true);

    fireEvent.click(screen.getByRole('button', { name: 'Yeni sürüme geç' }));
    fireEvent.click(screen.getByRole('button', { name: 'Onayla ve geç' }));

    expect(await screen.findByText('Bu açılış zaten en yeni çıktı sürümünü kullanıyor.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Onayla ve geç' })).not.toBeInTheDocument();
  });
  const set = (versionNo: number, descriptions: string[]) => ({
    id: versionNo,
    courseId: 7,
    versionNo,
    source: 'Bologna',
    createdAt: '',
    outcomes: descriptions.map((description) => ({ description })),
  });

  it('Çıktı sürümleri yüklenirken durum mesajı gösterir', () => {
    api.listOutcomeSets.mockReturnValue(new Promise(() => {}));
    renderBanner(true);
    fireEvent.click(screen.getByRole('button', { name: 'Farkı gör' }));
    expect(screen.getByRole('status')).toHaveTextContent('Yükleniyor…');
  });

  it('Çıktı sürümleri yüklenemezse hata ve Tekrar dene gösterir; tekrar dene yeniden ister', async () => {
    api.listOutcomeSets.mockRejectedValueOnce({ response: { status: 500, data: { message: 'Sunucu hatası.' } } });
    api.listOutcomeSets.mockResolvedValueOnce([set(1, ['Eski']), set(2, ['Yeni'])]);
    renderBanner(true);
    fireEvent.click(screen.getByRole('button', { name: 'Farkı gör' }));
    expect(await screen.findByText('Sunucu hatası.')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Tekrar dene' }));
    expect(await screen.findByText('Yeni')).toBeInTheDocument();
    expect(api.listOutcomeSets).toHaveBeenCalledTimes(2);
  });

  it('Hatadan sonra Tekrar dene sürerken yükleniyor mesajı gösterir', async () => {
    api.listOutcomeSets.mockRejectedValueOnce({ response: { status: 500, data: { message: 'Sunucu hatası.' } } });
    api.listOutcomeSets.mockReturnValueOnce(new Promise(() => {}));
    renderBanner(true);
    fireEvent.click(screen.getByRole('button', { name: 'Farkı gör' }));
    expect(await screen.findByText('Sunucu hatası.')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Tekrar dene' }));
    expect(await screen.findByRole('status')).toHaveTextContent('Yükleniyor…');
    expect(screen.queryByText('Sunucu hatası.')).not.toBeInTheDocument();
  });

  it('Hedef sürüm listede yoksa "Sürüm bilgisi bulunamadı" gösterir', async () => {
    api.listOutcomeSets.mockResolvedValue([set(1, ['Eski'])]);
    renderBanner(true);
    fireEvent.click(screen.getByRole('button', { name: 'Farkı gör' }));
    expect(await screen.findByText('Sürüm bilgisi bulunamadı')).toBeInTheDocument();
    expect(screen.queryByRole('listitem')).not.toBeInTheDocument();
  });

  it('Mevcut sürüm yoksa "sürüm yok → v2" yazar ve tüm çıktılar eklenmiş görünür', async () => {
    api.listOutcomeSets.mockResolvedValue([set(2, ['Bir', 'İki'])]);
    renderBanner(true, { ...offering, outcomeSetVersionNo: null });
    expect(screen.getByText(/sürüm yok → v2/)).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Farkı gör' }));
    await screen.findByText('Bir');
    const rows = screen.getAllByRole('listitem');
    expect(rows).toHaveLength(2);
    rows.forEach((row) => expect(row).toHaveAttribute('data-status', 'added'));
  });

  it('Geçiş sürerken Vazgeç devre dışıdır ve modal kapatılamaz', async () => {
    api.upgradeOutcomeSet.mockReturnValue(new Promise(() => {}));
    renderBanner(true);
    fireEvent.click(screen.getByRole('button', { name: 'Yeni sürüme geç' }));
    fireEvent.click(screen.getByRole('button', { name: 'Onayla ve geç' }));

    expect(await screen.findByRole('button', { name: 'Geçiliyor...' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Vazgeç' })).toBeDisabled();
    fireEvent.click(screen.getByRole('button', { name: 'Kapat' }));
    expect(screen.getByRole('dialog')).toBeInTheDocument();
  });

  it('Yeni denemede önceki hata temizlenir', async () => {
    api.upgradeOutcomeSet
      .mockRejectedValueOnce({ response: { status: 409, data: { message: 'İlk hata.' } } })
      .mockReturnValueOnce(new Promise(() => {}));
    renderBanner(true);
    fireEvent.click(screen.getByRole('button', { name: 'Yeni sürüme geç' }));
    fireEvent.click(screen.getByRole('button', { name: 'Onayla ve geç' }));
    expect(await screen.findByText('İlk hata.')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Yeni sürüme geç' }));
    fireEvent.click(screen.getByRole('button', { name: 'Onayla ve geç' }));
    await waitFor(() => expect(screen.queryByText('İlk hata.')).not.toBeInTheDocument());
  });

  it.each([
    [403, 'FORBIDDEN_SCOPE', 'Bu işlem için yetkiniz yok.'],
    [409, 'TERM_LOCKED', 'Dönem kilitli; yalnızca Aktif dönemde sürüm değiştirilebilir.'],
  ])('Sunucu %i (%s) dönerse mesajı gösterir', async (status, code, message) => {
    api.upgradeOutcomeSet.mockRejectedValue({ response: { status, data: { code, message } } });
    renderBanner(true);
    fireEvent.click(screen.getByRole('button', { name: 'Yeni sürüme geç' }));
    fireEvent.click(screen.getByRole('button', { name: 'Onayla ve geç' }));
    expect(await screen.findByText(message)).toBeInTheDocument();
  });
});
