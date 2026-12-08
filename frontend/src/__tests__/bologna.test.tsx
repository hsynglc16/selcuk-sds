// src/__tests__/bologna.test.tsx
import { describe, expect, it, vi } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { diffOutcomes, fetchProgress, fieldChanges, isDecidable, nextFetchAction, outcomeVersionLabel } from '../lib/bologna';
import { clampMappings, toMappingPayload, toMappingState, toggleQuestion } from '../lib/outcomeMapping';
import { getOfferingCapabilities, outcomeSetUpgrade } from '../lib/access';
import { ImportItemRow } from '../components/bologna/ImportItemRow';
import type { BolognaImportItemDto, BolognaImportSummaryDto, CourseFieldsDto, MeProfileDto, StaffRole, TermStatus } from '../types';

const fields = (over: Partial<CourseFieldsDto> = {}): CourseFieldsDto => ({
  courseCode: '3301151',
  courseName: 'MATEMATİK-1',
  semester: 1,
  ects: 6,
  courseType: 'Compulsory',
  theoryHours: 4,
  practiceHours: 0,
  isActiveInCatalog: true,
  ...over,
});

const item = (over: Partial<BolognaImportItemDto> = {}): BolognaImportItemDto => ({
  id: 1,
  changeKind: 'Changed',
  detailStatus: 'Fetched',
  decision: 'Pending',
  isBlocked: false,
  outcomesChanged: false,
  matchedCourseId: 7,
  current: fields(),
  incoming: fields(),
  currentOutcomes: [],
  incomingOutcomes: [],
  currentOutcomeVersionNo: null,
  ...over,
});

const summary = (over: Partial<BolognaImportSummaryDto> = {}): BolognaImportSummaryDto => ({
  id: 3,
  departmentId: 1,
  status: 'Fetching',
  startedAt: '2026-12-08T08:00:00Z',
  startedByFullName: 'Başkan',
  totalItems: 118,
  pendingDetails: 0,
  failedDetails: 0,
  ...over,
});

describe('diffOutcomes', () => {
  it('Boşluk ve Türkçe büyük/küçük harf farkını değişiklik saymaz', () => {
    const rows = diffOutcomes(['Limit  bulur.'], ['  LİMİT bulur. ']);
    expect(rows).toEqual([{ text: '  LİMİT bulur. ', status: 'kept' }]);
  });

  it('Eklenen ve kaldırılan çıktıları işaretler', () => {
    const rows = diffOutcomes(['A çıktısı', 'B çıktısı'], ['A çıktısı', 'C çıktısı']);
    expect(rows).toEqual([
      { text: 'A çıktısı', status: 'kept' },
      { text: 'B çıktısı', status: 'removed' },
      { text: 'C çıktısı', status: 'added' },
    ]);
  });

  it('Sıra değişikliğini fark olarak gösterir', () => {
    const rows = diffOutcomes(['A', 'B'], ['B', 'A']);
    expect(rows.some((r) => r.status !== 'kept')).toBe(true);
  });
});

describe('fieldChanges', () => {
  it('Yalnızca değişen alanları döner', () => {
    const changes = fieldChanges(fields(), fields({ ects: 5, theoryHours: 3 }));
    expect(changes.map((c) => c.key)).toEqual(['ects', 'hours']);
    expect(changes[0]).toMatchObject({ label: 'AKTS', from: '6', to: '5' });
    expect(changes[1]).toMatchObject({ from: '4 / 0', to: '3 / 0' });
  });

  it('Gelen saat bilgisi yoksa (null) saat değişikliği göstermez', () => {
    expect(fieldChanges(fields(), fields({ theoryHours: null, practiceHours: null }))).toEqual([]);
    const changes = fieldChanges(fields(), fields({ theoryHours: null, practiceHours: 2 }));
    expect(changes).toEqual([{ key: 'hours', label: 'T/U saati', from: '4 / 0', to: '4 / 2' }]);
  });

  it('Eşleşen ders yoksa (yeni ders) fark listesi boştur', () => {
    expect(fieldChanges(null, fields())).toEqual([]);
  });
});

describe('Getirme döngüsü', () => {
  it('Bekleyen detay varsa getirmeye devam eder', () => {
    expect(nextFetchAction(summary({ pendingDetails: 5 }))).toBe('fetch');
  });
  it('Yalnızca başarısızlar kaldıysa durur ve tekrar denemeyi önerir', () => {
    expect(nextFetchAction(summary({ failedDetails: 2 }))).toBe('retry');
  });
  it('Hazır batch karşılaştırmaya geçer', () => {
    expect(nextFetchAction(summary({ status: 'Ready' }))).toBe('ready');
  });
  it('İlerleme yüzdesi işlenen ders sayısından hesaplanır', () => {
    expect(fetchProgress(summary({ pendingDetails: 76, failedDetails: 0 }))).toEqual({ done: 42, total: 118 });
  });
});

describe('Karar verilebilirlik ve sürüm etiketi', () => {
  it('Değişmeyen ve yinelenen kodlu satırlara karar verilemez', () => {
    expect(isDecidable(item({ changeKind: 'Unchanged' }))).toBe(false);
    expect(isDecidable(item({ isBlocked: true }))).toBe(false);
    expect(isDecidable(item({ changeKind: 'New' }))).toBe(true);
  });
  it('Sürüm etiketi kaynağı Türkçe gösterir', () => {
    expect(outcomeVersionLabel(2, 'Bologna')).toBe('v2 · Bologna');
    expect(outcomeVersionLabel(1, 'Manual')).toBe('v1 · Elle');
    expect(outcomeVersionLabel(null, null)).toBe('—');
  });
});

describe('Soru eşlemesi yardımcıları', () => {
  const outcomes = [
    { id: 11, code: 'DÖÇ1', orderNo: 1, description: 'A', mappedQuestionNumbers: [1, 2] },
    { id: 12, code: 'DÖÇ2', orderNo: 2, description: 'B', mappedQuestionNumbers: [] },
  ];

  it('Kayıtlı eşlemeden durum üretir ve istek gövdesine geri çevirir', () => {
    const state = toMappingState(outcomes);
    expect(state).toEqual({ 11: [1, 2], 12: [] });
    expect(toMappingPayload(state)).toEqual([
      { learningOutcomeId: 11, mappedQuestionNumbers: [1, 2] },
      { learningOutcomeId: 12, mappedQuestionNumbers: [] },
    ]);
  });

  it('Soru açıp kapatır ve sıralı tutar', () => {
    expect(toggleQuestion({ 11: [3] }, 11, 1)).toEqual({ 11: [1, 3] });
    expect(toggleQuestion({ 11: [1, 3] }, 11, 3)).toEqual({ 11: [1] });
  });

  it('Soru sayısı azalınca aralık dışı soruları atar', () => {
    expect(clampMappings({ 11: [1, 4, 6] }, 4)).toEqual({ 11: [1, 4] });
  });
});

describe('Çıktı sürümü yükseltme yetkisi ve bandı', () => {
  const BM = { id: 1, code: 'BM', name: 'Bilgisayar Mühendisliği' };
  const base: MeProfileDto = {
    user: { id: 10, personnelId: '10', fullName: 'X', email: 'x@selcuk.edu.tr', mustChangePassword: false, isFacultyManagement: false },
    isFacultyManagement: false,
    headOfDepartments: [],
    offerings: [],
  };
  const staff = (role: StaffRole, termStatus: TermStatus): MeProfileDto => ({
    ...base,
    offerings: [{ offeringId: 5, courseCode: 'C', courseName: 'C', termId: 1, academicYear: '2026-2027', season: 'Fall', termStatus, role }],
  });
  const offering = (termStatus: TermStatus) => ({
    id: 5,
    departmentId: 1,
    termStatus,
    outcomeSetVersionNo: 1,
    latestOutcomeSetVersionNo: 2,
  });

  it('Aktif dönemde sorumlu, bölüm başkanı ve Dekanlık yükseltebilir; yardımcı yükseltemez', () => {
    expect(getOfferingCapabilities(staff('Responsible', 'Active'), offering('Active')).canUpgradeOutcomeSet).toBe(true);
    expect(getOfferingCapabilities({ ...base, headOfDepartments: [BM] }, offering('Active')).canUpgradeOutcomeSet).toBe(true);
    expect(getOfferingCapabilities({ ...base, isFacultyManagement: true }, offering('Active')).canUpgradeOutcomeSet).toBe(true);
    expect(getOfferingCapabilities(staff('Assistant', 'Active'), offering('Active')).canUpgradeOutcomeSet).toBe(false);
  });

  it('Kapalı dönemde kimse yükseltemez', () => {
    expect(getOfferingCapabilities(staff('Responsible', 'Closed'), offering('Closed')).canUpgradeOutcomeSet).toBe(false);
  });

  it('Bant yalnızca daha yeni sürüm varsa bilgi döner', () => {
    expect(outcomeSetUpgrade(offering('Active'))).toEqual({ from: 1, to: 2 });
    expect(outcomeSetUpgrade({ ...offering('Active'), latestOutcomeSetVersionNo: 1 })).toBeNull();
    expect(outcomeSetUpgrade({ ...offering('Active'), outcomeSetVersionNo: null })).toEqual({ from: null, to: 2 });
  });
});

describe('Karşılaştırma ekranı fark gösterimi (ImportItemRow)', () => {
  const renderRow = (it: BolognaImportItemDto, checked = false, onToggle = () => {}) =>
    render(
      <table>
        <tbody>
          <ImportItemRow item={it} checked={checked} onToggle={onToggle} />
        </tbody>
      </table>
    );

  it('Değişen alanda eski değer üstü çizili, yeni değer vurgulu görünür', () => {
    renderRow(item({ incoming: fields({ ects: 5 }) }));
    expect(screen.getByText('6').tagName).toBe('DEL');
    expect(screen.getByText('5').tagName).toBe('INS');
  });

  it('Satır açılınca eklenen ve kaldırılan çıktılar ayrı işaretlenir', () => {
    renderRow(
      item({ outcomesChanged: true, currentOutcomes: ['Eski çıktı'], incomingOutcomes: ['Yeni çıktı'], currentOutcomeVersionNo: 1 })
    );
    fireEvent.click(screen.getByRole('button', { name: /çıktı farkı/i }));
    expect(screen.getByText('Eski çıktı').closest('li')).toHaveAttribute('data-status', 'removed');
    expect(screen.getByText('Yeni çıktı').closest('li')).toHaveAttribute('data-status', 'added');
    expect(screen.getByText('Eklendi:')).toHaveClass('sr-only');
    expect(screen.getByText('Kaldırıldı:')).toHaveClass('sr-only');
    expect(screen.getByRole('button', { name: /çıktı farkı/i })).toHaveAttribute('aria-expanded', 'true');
  });

  it('Yeni dersin çıktıları açılınca hepsi eklendi olarak işaretlenir', () => {
    renderRow(item({ changeKind: 'New', current: null, incomingOutcomes: ['Bir', 'İki'] }));
    const button = screen.getByRole('button', { name: /çıktı farkı/i });
    expect(button).toHaveAttribute('aria-expanded', 'false');
    fireEvent.click(button);
    expect(screen.getByText(/Mevcut sürüm yok/)).toBeInTheDocument();
    expect(screen.getByText('Bir').closest('li')).toHaveAttribute('data-status', 'added');
    expect(screen.getByText('İki').closest('li')).toHaveAttribute('data-status', 'added');
    expect(document.getElementById(button.getAttribute('aria-controls')!)).not.toBeNull();
  });

  it('Değişmeyen satırda onay kutusu yoktur', () => {
    renderRow(item({ changeKind: 'Unchanged' }));
    expect(screen.queryByRole('checkbox')).toBeNull();
  });

  it('Kaldırılan ders satırı katalog değişikliğini gösterir', () => {
    renderRow(item({ changeKind: 'Removed', incoming: fields({ isActiveInCatalog: false }) }));
    expect(screen.getByText('Aktif').tagName).toBe('DEL');
    expect(screen.getByText('Katalogda yok').tagName).toBe('INS');
    expect(screen.getByRole('checkbox')).toBeEnabled();
  });

  it('Yinelenen kodlu satırın onay kutusu kapalıdır ve uyarısı görünür', () => {
    renderRow(item({ changeKind: 'New', isBlocked: true, current: null, warning: 'Yinelenen kod' }));
    expect(screen.getByRole('checkbox')).toBeDisabled();
    expect(screen.getByText('Yinelenen kod')).toBeInTheDocument();
    expect(screen.getByRole('checkbox')).toHaveAccessibleDescription('Yinelenen kod');
  });

  it('Onay kutusu değişince onToggle çağrılır', () => {
    const onToggle = vi.fn();
    renderRow(item({ changeKind: 'New', current: null }), false, onToggle);
    fireEvent.click(screen.getByRole('checkbox'));
    expect(onToggle).toHaveBeenCalledTimes(1);
  });
});
