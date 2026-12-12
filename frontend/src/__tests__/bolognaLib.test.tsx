import { describe, expect, it } from 'vitest';
import { bolognaProgramIdFromInput, diffOutcomes, fetchProgress, fieldChanges, nextFetchAction } from '../lib/bologna';
import { getOfferingCapabilities, outcomeSetUpgrade } from '../lib/access';
import type { BolognaImportSummaryDto, CourseFieldsDto, MeProfileDto, TermStatus } from '../types';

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

describe('fieldChanges ders adı karşılaştırması', () => {
  it('Yalnızca büyük/küçük harf ve boşluk farkı olan ders adını değişiklik saymaz', () => {
    expect(fieldChanges(fields(), fields({ courseName: '  matematik-1 ' }))).toEqual([]);
    expect(fieldChanges(fields({ courseName: 'Veri  Yapıları' }), fields({ courseName: 'VERİ YAPILARI' }))).toEqual([]);
  });

  it('Gerçek ad değişikliğini gösterir', () => {
    const changes = fieldChanges(fields(), fields({ courseName: 'MATEMATİK-2' }));
    expect(changes).toEqual([{ key: 'courseName', label: 'Ders adı', from: 'MATEMATİK-1', to: 'MATEMATİK-2' }]);
  });
});

describe('diffOutcomes Türkçe harfler', () => {
  it("'IŞIK' ile 'ışık' aynı sayılır", () => {
    expect(diffOutcomes(['IŞIK'], ['ışık'])).toEqual([{ text: 'ışık', status: 'kept' }]);
  });

  it("'ISIK' ile 'isik' farklı sayılır (tr-TR: I → ı)", () => {
    expect(diffOutcomes(['ISIK'], ['isik']).some((r) => r.status !== 'kept')).toBe(true);
  });
});

describe('Getirme döngüsü uç durumları', () => {
  it('Boş batch için ilerleme 0/0 olur', () => {
    expect(fetchProgress(summary({ totalItems: 0 }))).toEqual({ done: 0, total: 0 });
  });

  it('Uygulanmış veya vazgeçilmiş batch kapalıdır', () => {
    expect(nextFetchAction(summary({ status: 'Applied' }))).toBe('closed');
    expect(nextFetchAction(summary({ status: 'Discarded', pendingDetails: 5 }))).toBe('closed');
  });
});

describe('Çıktı sürümü yükseltme uç durumları', () => {
  const base: MeProfileDto = {
    user: { id: 10, personnelId: '10', fullName: 'X', email: 'x@selcuk.edu.tr', mustChangePassword: false, isFacultyManagement: false },
    isFacultyManagement: false,
    headOfDepartments: [],
    offerings: [],
  };
  const offering = (termStatus: TermStatus) => ({
    id: 5,
    departmentId: 1,
    termStatus,
    outcomeSetVersionNo: 1,
    latestOutcomeSetVersionNo: 2,
  });

  it('Taslak dönemde kimse yükseltemez', () => {
    expect(getOfferingCapabilities({ ...base, isFacultyManagement: true }, offering('Draft')).canUpgradeOutcomeSet).toBe(false);
    expect(
      getOfferingCapabilities(
        {
          ...base,
          offerings: [{ offeringId: 5, courseCode: 'C', courseName: 'C', termId: 1, academicYear: '2026-2027', season: 'Fall', termStatus: 'Draft', role: 'Responsible' }],
        },
        offering('Draft')
      ).canUpgradeOutcomeSet
    ).toBe(false);
  });

  it('Başka bölümün başkanı yükseltemez', () => {
    const otherHead = { ...base, headOfDepartments: [{ id: 2, code: 'EE', name: 'Elektrik-Elektronik Mühendisliği' }] };
    expect(getOfferingCapabilities(otherHead, offering('Active')).canUpgradeOutcomeSet).toBe(false);
  });

  it('Güncel sürümde veya açılış yokken bant bilgisi dönmez', () => {
    expect(outcomeSetUpgrade({ outcomeSetVersionNo: 2, latestOutcomeSetVersionNo: 2 })).toBeNull();
    expect(outcomeSetUpgrade(undefined)).toBeNull();
  });
});

describe('bolognaProgramIdFromInput', () => {
  it('extracts the program id from a pasted bolognayeni address', () => {
    expect(bolognaProgramIdFromInput('https://bolognayeni.selcuk.edu.tr/teknoloji_fakultesi-bilgisayar_muhendisligi/dersler'))
      .toBe('teknoloji_fakultesi-bilgisayar_muhendisligi');
    expect(bolognaProgramIdFromInput('bolognayeni.selcuk.edu.tr/Teknoloji_Fakultesi-Makine_Muhendisligi'))
      .toBe('teknoloji_fakultesi-makine_muhendisligi');
  });

  it('leaves a typed id as is (lower-cased)', () => {
    expect(bolognaProgramIdFromInput('Teknoloji_fakultesi-mekatronik_muhendisligi')).toBe('teknoloji_fakultesi-mekatronik_muhendisligi');
  });

  it('uses the Bologna address configured by the System Admin', () => {
    const base = 'https://bologna2.selcuk.edu.tr/';
    expect(bolognaProgramIdFromInput('https://bologna2.selcuk.edu.tr/teknoloji_fakultesi-makine_muhendisligi/dersler', base))
      .toBe('teknoloji_fakultesi-makine_muhendisligi');
    expect(bolognaProgramIdFromInput('http://www.bologna2.selcuk.edu.tr/Teknoloji_Fakultesi-Mekatronik_Muhendisligi', base))
      .toBe('teknoloji_fakultesi-mekatronik_muhendisligi');
    // A site under a sub-path, e.g. https://www.selcuk.edu.tr/bologna
    expect(bolognaProgramIdFromInput('https://www.selcuk.edu.tr/bologna/teknoloji_fakultesi-bilgisayar_muhendisligi/dersler', 'https://www.selcuk.edu.tr/bologna'))
      .toBe('teknoloji_fakultesi-bilgisayar_muhendisligi');
  });

  it('does not take a path from another site as a program id source', () => {
    // An address on a different host is left untouched; the backend validation then rejects it.
    expect(bolognaProgramIdFromInput('https://bolognayeni.selcuk.edu.tr/x/dersler', 'https://bologna2.selcuk.edu.tr'))
      .toBe('https://bolognayeni.selcuk.edu.tr/x/dersler');
  });
});
