# Sub-project 2B — Frontend: Bologna Import v2 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Move the frontend to the 2A API: staged department import (progress → comparison → apply), versioned learning outcomes in the catalog, the "outcomes updated" banner on the offering page, and a read-only outcome list in exam wizard step 5. The old browser-side Bologna scraping is removed.

**Architecture:** Pure helpers (`src/lib/bologna.ts`, `src/lib/outcomeMapping.ts`, plus one rule in `src/lib/access.ts`) hold every decision that tests need to check. Small presentational components (`ImportItemRow`, `OutcomeSetUpgradeBanner`, `OutcomeMappingStep`, `OutcomeSetHistory`) render them. A new page `BolognaImportPage` (`/department/bologna-imports/:batchId`) drives the batch. Existing pages only gain wiring.

**Tech Stack:** React 18 + TypeScript, TanStack Query 5, axios, Tailwind, Vitest + Testing Library.

**Spec:** `docs/superpowers/specs/2026-12-08-subproject-2-bologna-import-design.md` §10, §12 (Vitest, Playwright).
**Prerequisite:** Plan 2A is implemented and `dotnet test` is green.

**Deviations (decided while planning):**
- **Apply dialog count.** Spec §10 says the apply dialog shows "Taslak dönemdeki X açılış yeni sürüme geçecek" *before* applying. The 2A API has no preview endpoint, so the dialog states the rule in general terms and the real count (`ApplyImportResultDto.draftOfferingsMoved`) is shown in the result message after applying.
- **Decisions are saved at apply time.** Checkbox state is local. Clicking "Uygula" first sends `PATCH /items` for every decidable row (checked → `Approved`, unchecked → `Rejected`), then `POST /apply`. This avoids one request per click. If the user leaves the page, the selection is lost. The batch itself stays and can be reopened.
- **Failed details can be skipped (user decision K6, 2026-12-08).** A batch becomes `Ready` only when no item is `Pending` or `Failed`. When only failed rows are left, the page offers two buttons:
  - "Başarısız olanları tekrar dene".
  - "Başarısız olanları dışarıda bırakıp devam et", which calls `POST /bologna-imports/{id}/skip-failed` (added to plan 2A). The skipped rows appear blocked, with their warning, in the comparison.

**Conventions:**
- Run frontend commands from `C:/Users/hsyng/OneDrive/Masaüstü/selcuk-sds/frontend`.
- Tests: `npx vitest run <file>`; whole suite `npm test`; type check + build `npm run build`.
- `tsconfig` has `noUnusedLocals`: remove every import a task makes unused.
- There is no git repository: **skip every commit step** unless the user asks for commits.

---

## File structure

| File | Responsibility |
|---|---|
| `src/types/index.ts` (modify) | New 2A DTOs; extended `DepartmentDto`, `SaveDepartmentRequest`, `CatalogCourseDto`, `OfferingDto`, `LearningOutcomeDto`; `BolognaCourseOutcomesResponse` removed |
| `src/api/client.ts` (modify) | `bolognaImportsApi`, outcome-set calls, upgrade call, new `completeExam` body; the whole "BOLOGNA LIVE PROXY PARSER" block removed |
| `vite.config.ts` (modify) | `/bologna-proxy` removed |
| `src/lib/bologna.ts` (new) | Labels, `fieldChanges`, `diffOutcomes`, `nextFetchAction`, `fetchProgress`, `isDecidable`, `outcomeVersionLabel` |
| `src/lib/outcomeMapping.ts` (new) | `toMappingState`, `toggleQuestion`, `clampMappings`, `toMappingPayload` |
| `src/lib/access.ts` (modify) | `canUpgradeOutcomeSet` capability, `outcomeSetUpgrade(offering)` |
| `src/components/bologna/ImportItemRow.tsx` (new) | One comparison row: checkbox, field diff, expandable outcome diff |
| `src/components/bologna/OutcomeSetHistory.tsx` (new) | Catalog row details: version history + "Elle yeni sürüm" editor |
| `src/components/OutcomeSetUpgradeBanner.tsx` (new) | Offering page banner: diff + upgrade with confirmation |
| `src/components/OutcomeMappingStep.tsx` (new) | Wizard step 5 body: read-only outcomes, question toggles |
| `src/pages/BolognaImportPage.tsx` (new) | Fetch progress, comparison tabs, apply/discard |
| `src/App.tsx` (modify) | Route `/department/bologna-imports/:batchId` |
| `src/pages/DepartmentPanelPage.tsx` (modify) | Catalog: new columns, "Bologna'dan güncelle", in-progress banner, row details; old lookup removed |
| `src/pages/FacultyPanelPage.tsx` (modify) | Department form: Bologna program id; table: last sync |
| `src/pages/OfferingDetailPage.tsx` (modify) | Renders the banner |
| `src/pages/ExamWizardPage.tsx` (modify) | Step 5 uses `OutcomeMappingStep`; Bologna fetch / add / delete removed |
| `src/pages/AuditLogsPage.tsx` (modify) | New action labels |
| `src/__tests__/bologna.test.tsx` (new) | All new Vitest tests |

---

### Task 1: Types

**Files:**
- Modify: `src/types/index.ts`

- [ ] **Step 1: Replace `LearningOutcomeDto` and delete `BolognaCourseOutcomesResponse` (lines 137–150)**

```ts
export interface LearningOutcomeDto {
  id: number;
  code: string;
  orderNo: number;
  description: string;
  mappedQuestionNumbers: number[];
}
```

- [ ] **Step 2: Extend the organization DTOs**

Add the following to `DepartmentDto`:

```ts
  bolognaProgramId?: string | null;
  bolognaSyncedAt?: string | null;
```

Add to `SaveDepartmentRequest`:

```ts
  bolognaProgramId?: string | null;
```

Add to `CatalogCourseDto`:

```ts
  courseType?: CourseType | null;
  theoryHours?: number | null;
  practiceHours?: number | null;
  isActiveInCatalog?: boolean;
  latestOutcomeVersionNo?: number | null;
  latestOutcomeSource?: OutcomeSetSource | null;
```

Add to `OfferingDto`:

```ts
  outcomeSetId?: number | null;
  outcomeSetVersionNo?: number | null;
  latestOutcomeSetVersionNo?: number | null;
```

The new fields are optional so that existing test fixtures still compile. The backend always sends them.

- [ ] **Step 3: Append the Bologna types at the end of the file**

```ts
// ---------- Bologna aktarımı (alt proje 2) ----------

export type CourseType = 'Compulsory' | 'Elective';

export type OutcomeSetSource = 'Bologna' | 'Manual';

export type ImportBatchStatus = 'Fetching' | 'Ready' | 'Applied' | 'Discarded';

export type ImportChangeKind = 'New' | 'Changed' | 'Unchanged' | 'Removed';

export type ImportDetailStatus = 'Pending' | 'Fetched' | 'Failed' | 'NotApplicable';

export type ImportDecision = 'Pending' | 'Approved' | 'Rejected';

export interface BolognaImportSummaryDto {
  id: number;
  departmentId: number;
  status: ImportBatchStatus;
  startedAt: string;
  startedByFullName: string;
  totalItems: number;
  pendingDetails: number;
  failedDetails: number;
}

export interface FetchDetailsResultDto {
  fetched: number;
  failed: number;
  remaining: number;
  status: ImportBatchStatus;
}

export interface CourseFieldsDto {
  courseCode: string;
  courseName: string;
  semester?: number | null;
  ects?: number | null;
  courseType?: CourseType | null;
  theoryHours?: number | null;
  practiceHours?: number | null;
  isActiveInCatalog: boolean;
}

export interface BolognaImportItemDto {
  id: number;
  changeKind: ImportChangeKind;
  detailStatus: ImportDetailStatus;
  decision: ImportDecision;
  isBlocked: boolean;
  outcomesChanged: boolean;
  error?: string | null;
  warning?: string | null;
  matchedCourseId?: number | null;
  current?: CourseFieldsDto | null;
  incoming: CourseFieldsDto;
  currentOutcomes: string[];
  incomingOutcomes: string[];
  currentOutcomeVersionNo?: number | null;
}

export interface BolognaImportDetailDto {
  summary: BolognaImportSummaryDto;
  items: BolognaImportItemDto[];
}

export interface ItemDecisionRequest {
  itemId: number;
  decision: ImportDecision;
}

export interface ApplyImportResultDto {
  created: number;
  updated: number;
  deactivated: number;
  rejected: number;
  outcomeSetsCreated: number;
  draftOfferingsMoved: number;
}

export interface LearningOutcomeItemDto {
  id: number;
  code: string;
  orderNo: number;
  description: string;
}

export interface LearningOutcomeSetDto {
  id: number;
  courseId: number;
  versionNo: number;
  source: OutcomeSetSource;
  note?: string | null;
  createdAt: string;
  createdByFullName?: string | null;
  outcomes: LearningOutcomeItemDto[];
}

export interface CreateOutcomeSetRequest {
  outcomes: { code?: string | null; description: string }[];
  note: string;
}

export interface OfferingOutcomeSetDto {
  offeringId: number;
  outcomeSetId?: number | null;
  versionNo?: number | null;
  latestVersionNo?: number | null;
}
```

- [ ] **Step 4: Type check (errors expected only where the removed type is used)**

Run: `npx tsc -b 2>&1 | grep -o "src/[^(]*" | sort -u`
Expected: `src/api/client.ts`, `src/pages/ExamWizardPage.tsx`. They are fixed in Tasks 2 and 9.

---

### Task 2: API client

**Files:**
- Modify: `src/api/client.ts`, `vite.config.ts`

- [ ] **Step 1: Delete the old Bologna code**
- Delete the whole `// ==================== BOLOGNA LIVE PROXY PARSER ====================` block (lines ~468–610: `cachedBolognaCourseListHtml`, `normalizeTurkishText`, `buildCandidateCourseCodes`, `BOLOGNA_PROGRAM_ID`, `fetchLiveBolognaOutcomesViaProxy`, `enhanceWithLiveBolognaIfNeeded`).
- Delete `catalogCoursesApi.lookupBolognaOutcomes` and `examsApi.getBolognaOutcomes`.
- Remove `BolognaCourseOutcomesResponse` from the type import.
- In `vite.config.ts`, delete the whole `'/bologna-proxy': { ... },` entry.

- [ ] **Step 2: Add the outcome-set calls to `catalogCoursesApi`**

```ts
  listOutcomeSets: async (courseId: number): Promise<LearningOutcomeSetDto[]> => {
    const { data } = await apiClient.get<LearningOutcomeSetDto[]>(`/catalog-courses/${courseId}/outcome-sets`);
    return data;
  },
  createOutcomeSet: async (courseId: number, payload: CreateOutcomeSetRequest): Promise<LearningOutcomeSetDto> => {
    const { data } = await apiClient.post<LearningOutcomeSetDto>(`/catalog-courses/${courseId}/outcome-sets`, payload);
    return data;
  },
```

- [ ] **Step 3: Add the upgrade call to `offeringsApi`**

```ts
  upgradeOutcomeSet: async (offeringId: number): Promise<OfferingOutcomeSetDto> => {
    const { data } = await apiClient.post<OfferingOutcomeSetDto>(`/offerings/${offeringId}/outcome-set/upgrade`);
    return data;
  },
```

- [ ] **Step 4: Add `bolognaImportsApi` after `auditLogsApi`**

```ts
// ==================== BOLOGNA IMPORT API ====================

export const bolognaImportsApi = {
  start: async (departmentId: number): Promise<BolognaImportSummaryDto> => {
    const { data } = await apiClient.post<BolognaImportSummaryDto>(`/departments/${departmentId}/bologna-imports`);
    return data;
  },
  current: async (departmentId: number): Promise<BolognaImportSummaryDto | null> => {
    const { data } = await apiClient.get<BolognaImportSummaryDto | null>(
      `/departments/${departmentId}/bologna-imports/current`
    );
    return data || null;
  },
  fetchDetails: async (batchId: number, take = 10): Promise<FetchDetailsResultDto> => {
    const { data } = await apiClient.post<FetchDetailsResultDto>(`/bologna-imports/${batchId}/fetch-details`, null, {
      params: { take },
    });
    return data;
  },
  get: async (batchId: number): Promise<BolognaImportDetailDto> => {
    const { data } = await apiClient.get<BolognaImportDetailDto>(`/bologna-imports/${batchId}`);
    return data;
  },
  decide: async (batchId: number, decisions: ItemDecisionRequest[]): Promise<number> => {
    const { data } = await apiClient.patch<number>(`/bologna-imports/${batchId}/items`, decisions);
    return data;
  },
  apply: async (batchId: number): Promise<ApplyImportResultDto> => {
    const { data } = await apiClient.post<ApplyImportResultDto>(`/bologna-imports/${batchId}/apply`);
    return data;
  },
  discard: async (batchId: number): Promise<number> => {
    const { data } = await apiClient.post<number>(`/bologna-imports/${batchId}/discard`);
    return data;
  },
  skipFailed: async (batchId: number): Promise<number> => {
    const { data } = await apiClient.post<number>(`/bologna-imports/${batchId}/skip-failed`);
    return data;
  },
};

/** `batchId` that the backend adds to a 409 IMPORT_IN_PROGRESS response. */
export function getConflictBatchId(err: unknown): number | undefined {
  if (!axios.isAxiosError(err)) return undefined;
  const id = (err.response?.data as { batchId?: unknown } | undefined)?.batchId;
  return typeof id === 'number' ? id : undefined;
}
```

`current` returns `data || null` because ASP.NET Core answers `Ok(null)` with `204 No Content`, and axios then gives an empty string.

- [ ] **Step 5: Replace `examsApi.completeExam`**

```ts
  completeExam: async (
    examId: number,
    outcomeMappings: { learningOutcomeId: number; mappedQuestionNumbers: number[] }[],
    questionCount?: number
  ): Promise<ExamSummaryDto> => {
    const { data } = await apiClient.post<ExamSummaryDto>(`/exams/${examId}/complete`, {
      questionCount,
      outcomeMappings,
    });
    return data;
  },
```

- [ ] **Step 6: Add the new types to the import list at the top**

`ApplyImportResultDto`, `BolognaImportDetailDto`, `BolognaImportSummaryDto`, `CreateOutcomeSetRequest`, `FetchDetailsResultDto`, `ItemDecisionRequest`, `LearningOutcomeSetDto`, `OfferingOutcomeSetDto` (keep the list alphabetical).

- [ ] **Step 7: Type check**

Run: `npx tsc -b 2>&1 | grep -o "src/[^(]*" | sort -u`
Expected: errors only in `src/pages/DepartmentPanelPage.tsx` (`lookupBolognaOutcomes`) and `src/pages/ExamWizardPage.tsx`. They are fixed in Tasks 7 and 9.

---

### Task 3: Pure helpers (TDD)

**Files:**
- Create: `src/lib/bologna.ts`, `src/lib/outcomeMapping.ts`, `src/__tests__/bologna.test.tsx`
- Modify: `src/lib/access.ts`

- [ ] **Step 1: Write the failing tests**

```tsx
// src/__tests__/bologna.test.tsx
import { describe, expect, it } from 'vitest';
import { diffOutcomes, fetchProgress, fieldChanges, isDecidable, nextFetchAction, outcomeVersionLabel } from '../lib/bologna';
import { clampMappings, toMappingPayload, toMappingState, toggleQuestion } from '../lib/outcomeMapping';
import { getOfferingCapabilities, outcomeSetUpgrade } from '../lib/access';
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
```

- [ ] **Step 2: Run them to verify they fail**

Run: `npx vitest run src/__tests__/bologna.test.tsx`
Expected: FAIL. The imports `../lib/bologna`, `../lib/outcomeMapping` and `outcomeSetUpgrade` cannot be resolved.

- [ ] **Step 3: Create `src/lib/bologna.ts`**

```ts
import type {
  BolognaImportItemDto,
  BolognaImportSummaryDto,
  CourseFieldsDto,
  CourseType,
  ImportChangeKind,
  OutcomeSetSource,
} from '../types';

export const CHANGE_KIND_LABELS: Record<ImportChangeKind, string> = {
  New: 'Yeni',
  Changed: 'Değişen',
  Removed: 'Kaldırılan',
  Unchanged: 'Değişmeyen',
};

export const COURSE_TYPE_LABELS: Record<CourseType, string> = {
  Compulsory: 'Z',
  Elective: 'S',
};

export const OUTCOME_SOURCE_LABELS: Record<OutcomeSetSource, string> = {
  Bologna: 'Bologna',
  Manual: 'Elle',
};

export function outcomeVersionLabel(versionNo?: number | null, source?: OutcomeSetSource | null): string {
  if (!versionNo) return '—';
  return source ? `v${versionNo} · ${OUTCOME_SOURCE_LABELS[source]}` : `v${versionNo}`;
}

/** Same normalization as backend `BolognaDiff`: trim, collapse whitespace, tr-TR lower case. */
export function normalizeOutcome(text: string): string {
  return text.trim().replace(/\s+/g, ' ').toLocaleLowerCase('tr-TR');
}

export interface OutcomeDiffRow {
  text: string;
  status: 'kept' | 'added' | 'removed';
}

/** Order-aware diff (LCS on normalized text). A reordered list shows removed + added rows. */
export function diffOutcomes(current: string[], incoming: string[]): OutcomeDiffRow[] {
  const a = current.map(normalizeOutcome);
  const b = incoming.map(normalizeOutcome);
  const lcs: number[][] = Array.from({ length: a.length + 1 }, () => new Array<number>(b.length + 1).fill(0));
  for (let i = a.length - 1; i >= 0; i--) {
    for (let j = b.length - 1; j >= 0; j--) {
      lcs[i][j] = a[i] === b[j] ? lcs[i + 1][j + 1] + 1 : Math.max(lcs[i + 1][j], lcs[i][j + 1]);
    }
  }
  const rows: OutcomeDiffRow[] = [];
  let i = 0;
  let j = 0;
  while (i < a.length && j < b.length) {
    if (a[i] === b[j]) {
      rows.push({ text: incoming[j], status: 'kept' });
      i++;
      j++;
    } else if (lcs[i + 1][j] >= lcs[i][j + 1]) {
      rows.push({ text: current[i++], status: 'removed' });
    } else {
      rows.push({ text: incoming[j++], status: 'added' });
    }
  }
  while (i < a.length) rows.push({ text: current[i++], status: 'removed' });
  while (j < b.length) rows.push({ text: incoming[j++], status: 'added' });
  return rows;
}

export interface FieldChange {
  key: 'courseName' | 'semester' | 'ects' | 'courseType' | 'hours' | 'catalog';
  label: string;
  from: string;
  to: string;
}

const show = (v: string | number | null | undefined) => (v === null || v === undefined || v === '' ? '—' : String(v));

/** Field-level differences between the catalog course and the Bologna row. Empty for new courses. */
export function fieldChanges(current: CourseFieldsDto | null | undefined, incoming: CourseFieldsDto): FieldChange[] {
  if (!current) return [];
  const type = (t?: CourseType | null) => (t ? COURSE_TYPE_LABELS[t] : '—');
  const hours = (f: CourseFieldsDto) => `${show(f.theoryHours)} / ${show(f.practiceHours)}`;
  const candidates: FieldChange[] = [
    { key: 'courseName', label: 'Ders adı', from: current.courseName, to: incoming.courseName },
    { key: 'semester', label: 'Yarıyıl', from: show(current.semester), to: show(incoming.semester) },
    { key: 'ects', label: 'AKTS', from: show(current.ects), to: show(incoming.ects) },
    { key: 'courseType', label: 'Z/S', from: type(current.courseType), to: type(incoming.courseType) },
    { key: 'hours', label: 'T/U saati', from: hours(current), to: hours(incoming) },
    {
      key: 'catalog',
      label: 'Katalog',
      from: current.isActiveInCatalog ? 'Aktif' : 'Katalogda yok',
      to: incoming.isActiveInCatalog ? 'Aktif' : 'Katalogda yok',
    },
  ];
  return candidates.filter((c) => c.from !== c.to);
}

export type FetchAction = 'fetch' | 'retry' | 'ready' | 'closed';

/** What the import page does next, from the latest batch summary. */
export function nextFetchAction(summary: BolognaImportSummaryDto): FetchAction {
  if (summary.status === 'Ready') return 'ready';
  if (summary.status !== 'Fetching') return 'closed';
  if (summary.pendingDetails > 0) return 'fetch';
  return summary.failedDetails > 0 ? 'retry' : 'fetch';
}

export function fetchProgress(summary: BolognaImportSummaryDto): { done: number; total: number } {
  return { done: summary.totalItems - summary.pendingDetails - summary.failedDetails, total: summary.totalItems };
}

/** Rows the user can approve or reject. */
export function isDecidable(item: BolognaImportItemDto): boolean {
  return item.changeKind !== 'Unchanged' && !item.isBlocked;
}
```

`nextFetchAction` returns `'fetch'` when nothing is pending or failed but the status is still `Fetching`. One more `fetch-details` call then makes the backend switch the batch to `Ready`.

- [ ] **Step 4: Create `src/lib/outcomeMapping.ts`**

```ts
import type { LearningOutcomeDto } from '../types';

/** Exam step 5 state: outcome id → mapped question numbers (sorted). */
export type MappingState = Record<number, number[]>;

export function toMappingState(outcomes: LearningOutcomeDto[]): MappingState {
  return Object.fromEntries(outcomes.map((o) => [o.id, [...o.mappedQuestionNumbers].sort((a, b) => a - b)]));
}

export function toggleQuestion(state: MappingState, outcomeId: number, questionNo: number): MappingState {
  const current = state[outcomeId] ?? [];
  const next = current.includes(questionNo)
    ? current.filter((q) => q !== questionNo)
    : [...current, questionNo].sort((a, b) => a - b);
  return { ...state, [outcomeId]: next };
}

export function clampMappings(state: MappingState, questionCount: number): MappingState {
  return Object.fromEntries(
    Object.entries(state).map(([id, qs]) => [Number(id), qs.filter((q) => q >= 1 && q <= questionCount)])
  );
}

export function toMappingPayload(state: MappingState): { learningOutcomeId: number; mappedQuestionNumbers: number[] }[] {
  return Object.entries(state).map(([id, qs]) => ({ learningOutcomeId: Number(id), mappedQuestionNumbers: qs }));
}
```

- [ ] **Step 5: Extend `src/lib/access.ts`**

Add the field to `OfferingCapabilities`:

```ts
  /** Move an Active-term offering to the newest outcome version (Responsible, head, Dekanlık). */
  canUpgradeOutcomeSet: boolean;
```

In `getOfferingCapabilities`, add to the returned object:

```ts
    canUpgradeOutcomeSet:
      (isFacultyManagement(profile) || headOfTarget || staffRole === 'Responsible') && status === 'Active',
```

Append:

```ts
/** Version change offered by the banner, or null when the offering already uses the newest set. */
export function outcomeSetUpgrade(
  offering: { outcomeSetVersionNo?: number | null; latestOutcomeSetVersionNo?: number | null } | null | undefined
): { from: number | null; to: number } | null {
  const latest = offering?.latestOutcomeSetVersionNo;
  if (!latest) return null;
  const current = offering?.outcomeSetVersionNo ?? null;
  return current === null || latest > current ? { from: current, to: latest } : null;
}
```

- [ ] **Step 6: Run the tests**

Run: `npx vitest run src/__tests__/bologna.test.tsx`
Expected: PASS (all tests in the file).

Run: `npx vitest run src/__tests__/access.test.tsx`
Expected: PASS. A test that compares the whole capabilities object with `toEqual` now fails because of the new field. Add `canUpgradeOutcomeSet` with the matching value to that expectation.

---

### Task 4: `ImportItemRow` (TDD)

**Files:**
- Create: `src/components/bologna/ImportItemRow.tsx`
- Test: `src/__tests__/bologna.test.tsx`

- [ ] **Step 1: Add the failing render tests**

Add to the imports of `bologna.test.tsx`:

```tsx
import { render, screen, fireEvent } from '@testing-library/react';
import { ImportItemRow } from '../components/bologna/ImportItemRow';
```

Append:

```tsx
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
  });

  it('Yinelenen kodlu satırın onay kutusu kapalıdır ve uyarısı görünür', () => {
    renderRow(item({ changeKind: 'New', isBlocked: true, current: null, warning: 'Yinelenen kod' }));
    expect(screen.getByRole('checkbox')).toBeDisabled();
    expect(screen.getByText('Yinelenen kod')).toBeInTheDocument();
  });

  it('Onay kutusu değişince onToggle çağrılır', () => {
    let toggled = 0;
    renderRow(item({ changeKind: 'New', current: null }), false, () => toggled++);
    fireEvent.click(screen.getByRole('checkbox'));
    expect(toggled).toBe(1);
  });
});
```

- [ ] **Step 2: Run to verify failure**

Run: `npx vitest run src/__tests__/bologna.test.tsx`
Expected: FAIL. `ImportItemRow` cannot be resolved.

- [ ] **Step 3: Implement**

```tsx
// src/components/bologna/ImportItemRow.tsx
import React, { useState } from 'react';
import { AlertTriangle, ChevronDown, ChevronUp } from 'lucide-react';
import { tdClass } from '../PanelShell';
import { COURSE_TYPE_LABELS, diffOutcomes, fieldChanges, isDecidable } from '../../lib/bologna';
import type { BolognaImportItemDto } from '../../types';

interface Props {
  item: BolognaImportItemDto;
  checked: boolean;
  onToggle: () => void;
}

/** One comparison row: decision checkbox, field diff (old struck out, new highlighted), outcome diff on expand. */
export const ImportItemRow: React.FC<Props> = ({ item, checked, onToggle }) => {
  const [open, setOpen] = useState(false);
  const changes = fieldChanges(item.current, item.incoming);
  const showsOutcomes = item.outcomesChanged || (item.changeKind === 'New' && item.incomingOutcomes.length > 0);
  const f = item.incoming;

  return (
    <>
      <tr className={item.isBlocked ? 'bg-red-50/40' : undefined}>
        <td className={tdClass}>
          {item.changeKind !== 'Unchanged' && (
            <input
              type="checkbox"
              aria-label={`${f.courseCode} onayla`}
              checked={checked}
              disabled={!isDecidable(item)}
              onChange={onToggle}
            />
          )}
        </td>
        <td className={`${tdClass} font-semibold`}>{f.courseCode}</td>
        <td className={tdClass}>
          <div>{f.courseName}</div>
          <div className="text-[11px] text-gray-500">
            {f.semester ?? '—'}. yarıyıl · {f.ects ?? '—'} AKTS · {f.courseType ? COURSE_TYPE_LABELS[f.courseType] : '—'} · T/U{' '}
            {f.theoryHours ?? '—'}/{f.practiceHours ?? '—'}
          </div>
          {(item.warning || item.error) && (
            <div className="mt-1 flex items-center gap-1 text-[11px] text-amber-700">
              <AlertTriangle className="w-3.5 h-3.5" />
              {item.error ?? item.warning}
            </div>
          )}
        </td>
        <td className={tdClass}>
          {changes.length === 0 ? (
            <span className="text-gray-400">—</span>
          ) : (
            <ul className="space-y-0.5">
              {changes.map((c) => (
                <li key={c.key}>
                  <span className="text-gray-500">{c.label}: </span>
                  <del className="text-red-600">{c.from}</del> → <ins className="no-underline font-semibold text-emerald-700">{c.to}</ins>
                </li>
              ))}
            </ul>
          )}
        </td>
        <td className={tdClass}>
          {showsOutcomes && (
            <button
              type="button"
              onClick={() => setOpen((v) => !v)}
              className="inline-flex items-center gap-1 text-xs font-semibold text-gray-700 hover:text-gray-900"
            >
              {open ? <ChevronUp className="w-3.5 h-3.5" /> : <ChevronDown className="w-3.5 h-3.5" />}
              Çıktı farkı
            </button>
          )}
        </td>
      </tr>
      {open && (
        <tr>
          <td />
          <td className={tdClass} colSpan={4}>
            <div className="text-[11px] text-gray-500 mb-1">
              {item.currentOutcomeVersionNo ? `Mevcut: v${item.currentOutcomeVersionNo}` : 'Mevcut sürüm yok'} → yeni sürüm
            </div>
            <ul className="space-y-1">
              {diffOutcomes(item.currentOutcomes, item.incomingOutcomes).map((row, i) => (
                <li
                  key={i}
                  data-status={row.status}
                  className={
                    row.status === 'added'
                      ? 'rounded bg-emerald-50 px-2 py-1 text-emerald-800'
                      : row.status === 'removed'
                      ? 'rounded bg-red-50 px-2 py-1 text-red-700 line-through'
                      : 'px-2 py-1 text-gray-700'
                  }
                >
                  <span aria-hidden="true">{row.status === 'added' ? '+ ' : row.status === 'removed' ? '− ' : ''}</span>
                  <span>{row.text}</span>
                </li>
              ))}
            </ul>
          </td>
        </tr>
      )}
    </>
  );
};
```

- [ ] **Step 4: Run the tests**

Run: `npx vitest run src/__tests__/bologna.test.tsx`
Expected: PASS.

---

### Task 5: `BolognaImportPage` and route

**Files:**
- Create: `src/pages/BolognaImportPage.tsx`
- Modify: `src/App.tsx`

- [ ] **Step 1: Create the page**

```tsx
// src/pages/BolognaImportPage.tsx
import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { RefreshCw } from 'lucide-react';
import { AppLayout } from '../components/AppLayout';
import { ImportItemRow } from '../components/bologna/ImportItemRow';
import {
  Alert,
  Card,
  Modal,
  dangerButtonClass,
  primaryButtonClass,
  secondaryButtonClass,
  thClass,
} from '../components/PanelShell';
import { bolognaImportsApi, extractErrorMessage } from '../api/client';
import { CHANGE_KIND_LABELS, fetchProgress, isDecidable, nextFetchAction } from '../lib/bologna';
import type { ApplyImportResultDto, BolognaImportSummaryDto, ImportChangeKind } from '../types';

const TAB_ORDER: ImportChangeKind[] = ['New', 'Changed', 'Removed', 'Unchanged'];

export const BolognaImportPage: React.FC = () => {
  const { batchId: batchIdParam } = useParams<{ batchId: string }>();
  const batchId = Number(batchIdParam);
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [error, setError] = useState<string | null>(null);
  const [summary, setSummary] = useState<BolognaImportSummaryDto | null>(null);
  const [fetching, setFetching] = useState(false);
  const cancelled = useRef(false);
  const [tab, setTab] = useState<ImportChangeKind>('New');
  const [approved, setApproved] = useState<Set<number>>(new Set());
  const [confirmApply, setConfirmApply] = useState(false);
  const [result, setResult] = useState<ApplyImportResultDto | null>(null);

  const { data: detail, refetch } = useQuery({
    queryKey: ['bologna-import', batchId],
    queryFn: () => bolognaImportsApi.get(batchId),
    enabled: Number.isFinite(batchId) && batchId > 0,
  });

  useEffect(() => {
    if (!detail) return;
    setSummary(detail.summary);
    setApproved(new Set(detail.items.filter((i) => i.decision === 'Approved').map((i) => i.id)));
  }, [detail]);

  /** Calls fetch-details until nothing is pending (or the user cancels). Failed rows stop the loop. */
  const runFetchLoop = useCallback(
    async (retryFailed: boolean) => {
      if (!summary) return;
      cancelled.current = false;
      setFetching(true);
      setError(null);
      try {
        let current = summary;
        let retryBudget = retryFailed ? Math.ceil(current.failedDetails / 20) : 0;
        while (!cancelled.current) {
          const action = nextFetchAction(current);
          if (action === 'retry' && retryBudget > 0) {
            retryBudget--;
          } else if (action !== 'fetch') {
            break;
          }
          await bolognaImportsApi.fetchDetails(batchId, action === 'retry' ? 20 : 10);
          const next = await bolognaImportsApi.current(current.departmentId);
          if (!next || next.id !== batchId) {
            // The batch became Ready (no longer "current") or was closed elsewhere.
            break;
          }
          current = next;
          setSummary(next);
        }
      } catch (err) {
        setError(extractErrorMessage(err, 'Ders ayrıntıları alınamadı.'));
      } finally {
        setFetching(false);
        await refetch();
      }
    },
    [batchId, summary, refetch]
  );

  // Start the loop automatically once, when the page opens on a Fetching batch.
  const autoStarted = useRef(false);
  useEffect(() => {
    if (summary && !autoStarted.current && nextFetchAction(summary) === 'fetch') {
      autoStarted.current = true;
      void runFetchLoop(false);
    }
  }, [summary, runFetchLoop]);
  useEffect(() => () => {
    cancelled.current = true;
  }, []);

  const discardMutation = useMutation({
    mutationFn: () => bolognaImportsApi.discard(batchId),
    onSuccess: () => {
      cancelled.current = true;
      queryClient.invalidateQueries({ queryKey: ['bologna-import-current'] });
      navigate('/department');
    },
    onError: (err) => setError(extractErrorMessage(err, 'Aktarım iptal edilemedi.')),
  });

  const skipFailedMutation = useMutation({
    mutationFn: () => bolognaImportsApi.skipFailed(batchId),
    onSuccess: () => void refetch(),
    onError: (err) => setError(extractErrorMessage(err, 'Başarısız dersler dışarıda bırakılamadı.')),
  });

  const items = useMemo(() => detail?.items ?? [], [detail]);
  const decidable = items.filter(isDecidable);

  const applyMutation = useMutation({
    mutationFn: async () => {
      await bolognaImportsApi.decide(
        batchId,
        decidable.map((i) => ({ itemId: i.id, decision: approved.has(i.id) ? 'Approved' : 'Rejected' }))
      );
      return bolognaImportsApi.apply(batchId);
    },
    onSuccess: (res) => {
      setConfirmApply(false);
      setResult(res);
      queryClient.invalidateQueries({ queryKey: ['catalog-courses'] });
      queryClient.invalidateQueries({ queryKey: ['departments'] });
      queryClient.invalidateQueries({ queryKey: ['bologna-import-current'] });
      void refetch();
    },
    onError: (err) => {
      setConfirmApply(false);
      setError(extractErrorMessage(err, 'Aktarım uygulanamadı.'));
    },
  });

  const toggle = (id: number) =>
    setApproved((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  const setTabSelection = (value: boolean) =>
    setApproved((prev) => {
      const next = new Set(prev);
      decidable.filter((i) => i.changeKind === tab).forEach((i) => (value ? next.add(i.id) : next.delete(i.id)));
      return next;
    });

  const breadcrumbs = [
    { label: 'Sınav Değerlendirme Sistemi', to: '/dashboard' },
    { label: 'Bölüm Paneli', to: '/department' },
    { label: "Bologna'dan güncelle" },
  ];

  if (!summary) {
    return (
      <AppLayout breadcrumbs={breadcrumbs}>
        <Alert kind="error" message={error} />
        <div className="h-40 bg-white rounded-2xl border border-gray-100 animate-pulse" />
      </AppLayout>
    );
  }

  const action = nextFetchAction(summary);
  const progress = fetchProgress(summary);
  const counts = Object.fromEntries(TAB_ORDER.map((k) => [k, items.filter((i) => i.changeKind === k).length]));
  const tabItems = items.filter((i) => i.changeKind === tab);
  const approvedCount = decidable.filter((i) => approved.has(i.id)).length;

  return (
    <AppLayout breadcrumbs={breadcrumbs}>
      <h1 className="text-2xl font-bold text-gray-900 mb-1">Bologna aktarımı #{summary.id}</h1>
      <p className="text-sm text-gray-500 mb-5">
        {summary.startedByFullName} · {new Date(summary.startedAt).toLocaleString('tr-TR')}
      </p>
      <Alert kind="error" message={error} onClose={() => setError(null)} />
      {result && (
        <Alert
          kind="success"
          message={`Uygulandı: ${result.created} yeni, ${result.updated} güncellenen, ${result.deactivated} pasifleştirilen ders; ${result.outcomeSetsCreated} yeni çıktı sürümü; Taslak dönemdeki ${result.draftOfferingsMoved} açılış yeni sürüme geçti; ${result.rejected} satır reddedildi.`}
        />
      )}

      {(action === 'fetch' || action === 'retry') && (
        <Card className="p-6 space-y-4">
          <div className="text-sm font-semibold text-gray-900">
            Ders ayrıntıları getiriliyor: {progress.done} / {progress.total} ders
          </div>
          <div className="h-2 rounded-full bg-gray-100 overflow-hidden">
            <div
              className="h-full bg-[#F5C518] transition-all"
              style={{ width: `${progress.total ? (progress.done / progress.total) * 100 : 0}%` }}
            />
          </div>
          {summary.failedDetails > 0 && !fetching && (
            <p className="text-xs text-amber-700">
              {summary.failedDetails} dersin ayrıntısı alınamadı. Tekrar deneyebilir ya da bu dersleri dışarıda bırakıp devam
              edebilirsiniz; dışarıda bırakılan dersler katalogda değişmez ve sonraki aktarımda yeniden denenir.
            </p>
          )}
          <div className="flex gap-2">
            {!fetching && (
              <button
                type="button"
                className={secondaryButtonClass}
                onClick={() => void runFetchLoop(action === 'retry')}
              >
                <RefreshCw className="w-3.5 h-3.5" />
                {action === 'retry' ? 'Başarısız olanları tekrar dene' : 'Devam et'}
              </button>
            )}
            {action === 'retry' && !fetching && (
              <button
                type="button"
                className={secondaryButtonClass}
                disabled={skipFailedMutation.isPending}
                onClick={() => skipFailedMutation.mutate()}
              >
                Başarısız olanları dışarıda bırakıp devam et
              </button>
            )}
            <button
              type="button"
              className={dangerButtonClass}
              disabled={discardMutation.isPending}
              onClick={() => discardMutation.mutate()}
            >
              İptal
            </button>
          </div>
        </Card>
      )}

      {(action === 'ready' || summary.status === 'Applied') && (
        <>
          <div role="tablist" aria-label="Değişiklik türleri" className="mb-4 flex gap-1 border-b border-gray-200">
            {TAB_ORDER.map((k) => (
              <button
                key={k}
                type="button"
                role="tab"
                aria-selected={tab === k}
                onClick={() => setTab(k)}
                className={`px-4 py-2.5 text-sm font-semibold -mb-px border-b-2 ${
                  tab === k ? 'border-[#F5C518] text-gray-900' : 'border-transparent text-gray-500 hover:text-gray-800'
                }`}
              >
                {CHANGE_KIND_LABELS[k]} ({counts[k]})
              </button>
            ))}
          </div>

          {summary.status === 'Ready' && tab !== 'Unchanged' && (
            <div className="mb-3 flex gap-2">
              <button type="button" className={secondaryButtonClass} onClick={() => setTabSelection(true)}>
                Tümünü onayla
              </button>
              <button type="button" className={secondaryButtonClass} onClick={() => setTabSelection(false)}>
                Tümünü reddet
              </button>
            </div>
          )}

          <Card className="overflow-x-auto">
            <table className="w-full">
              <thead className="bg-gray-50/80 border-b border-gray-100">
                <tr>
                  <th className={thClass} />
                  <th className={thClass}>Kod</th>
                  <th className={thClass}>Ders</th>
                  <th className={thClass}>Alan farkı</th>
                  <th className={thClass} />
                </tr>
              </thead>
              <tbody className="divide-y divide-gray-100">
                {tabItems.map((i) => (
                  <ImportItemRow key={i.id} item={i} checked={approved.has(i.id)} onToggle={() => toggle(i.id)} />
                ))}
              </tbody>
            </table>
          </Card>

          {summary.status === 'Ready' && (
            <div className="mt-5 flex justify-end gap-2">
              <button
                type="button"
                className={dangerButtonClass}
                disabled={discardMutation.isPending}
                onClick={() => discardMutation.mutate()}
              >
                Aktarımı iptal et
              </button>
              <button type="button" className={primaryButtonClass} onClick={() => setConfirmApply(true)}>
                Uygula ({approvedCount} onaylı)
              </button>
            </div>
          )}
        </>
      )}

      {summary.status === 'Discarded' && <p className="text-sm text-gray-600">Bu aktarım iptal edildi.</p>}

      {confirmApply && (
        <Modal title="Aktarımı uygula" onClose={() => setConfirmApply(false)}>
          <div className="space-y-3 text-xs text-gray-700">
            <p>
              {approvedCount} onaylı değişiklik uygulanacak; onaylanmayan {decidable.length - approvedCount} satır reddedilmiş
              sayılır.
            </p>
            <p>
              Çıktısı değişen derslerde yeni sürüm oluşur. Taslak dönemdeki açılışlar yeni sürüme kendiliğinden geçer; Aktif
              dönemdeki açılışlar eski sürümde kalır, Kapalı ve Arşiv dönemler hiç değişmez.
            </p>
          </div>
          <div className="flex justify-end gap-2 pt-4">
            <button type="button" className={secondaryButtonClass} onClick={() => setConfirmApply(false)}>
              Vazgeç
            </button>
            <button
              type="button"
              className={primaryButtonClass}
              disabled={applyMutation.isPending}
              onClick={() => applyMutation.mutate()}
            >
              {applyMutation.isPending ? 'Uygulanıyor...' : 'Uygula'}
            </button>
          </div>
        </Modal>
      )}
    </AppLayout>
  );
};
```

Why the loop reads `current` and not `GET /bologna-imports/{id}`: the summary endpoint is small, while the detail endpoint returns all ~120 items with their outcomes. When the batch turns `Ready` it is still "current" (`Fetching|Ready`), so `next.id === batchId` keeps holding and `nextFetchAction` returns `'ready'`, which ends the loop. The `!next` branch only covers a batch discarded in another tab.

- [ ] **Step 2: Add the route in `App.tsx` after `/department`**

```tsx
        <Route
          path="/department/bologna-imports/:batchId"
          element={
            <ProtectedRoute require="management">
              <BolognaImportPage />
            </ProtectedRoute>
          }
        />
```

Also add `import { BolognaImportPage } from './pages/BolognaImportPage';`.

- [ ] **Step 3: Type check**

Run: `npx tsc -b 2>&1 | grep -o "src/[^(]*" | sort -u`
Expected: only the files from Task 2 Step 7 remain.

---

### Task 6: `OutcomeSetHistory` (catalog row details)

**Files:**
- Create: `src/components/bologna/OutcomeSetHistory.tsx`

- [ ] **Step 1: Implement**

```tsx
// src/components/bologna/OutcomeSetHistory.tsx
import React, { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Plus, Trash2 } from 'lucide-react';
import { Alert, Field, inputClass, primaryButtonClass, secondaryButtonClass } from '../PanelShell';
import { catalogCoursesApi, extractErrorMessage } from '../../api/client';
import { outcomeVersionLabel } from '../../lib/bologna';

interface Props {
  courseId: number;
  /** Head of the course's department or Dekanlık: may add a manual version. */
  canEdit: boolean;
}

/** Version history of a catalog course and the "Elle yeni sürüm" editor (spec K4). */
export const OutcomeSetHistory: React.FC<Props> = ({ courseId, canEdit }) => {
  const queryClient = useQueryClient();
  const [draft, setDraft] = useState<{ code: string; description: string }[] | null>(null);
  const [note, setNote] = useState('');
  const [error, setError] = useState<string | null>(null);

  const { data: sets = [], isLoading } = useQuery({
    queryKey: ['outcome-sets', courseId],
    queryFn: () => catalogCoursesApi.listOutcomeSets(courseId),
  });

  const createMutation = useMutation({
    mutationFn: () =>
      catalogCoursesApi.createOutcomeSet(courseId, {
        note: note.trim(),
        outcomes: (draft ?? []).map((o) => ({ code: o.code.trim() || null, description: o.description.trim() })),
      }),
    onSuccess: () => {
      setDraft(null);
      setNote('');
      setError(null);
      queryClient.invalidateQueries({ queryKey: ['outcome-sets', courseId] });
      queryClient.invalidateQueries({ queryKey: ['catalog-courses'] });
    },
    onError: (err) => setError(extractErrorMessage(err, 'Yeni sürüm kaydedilemedi.')),
  });

  const startDraft = () => {
    const latest = sets[0];
    setDraft(latest ? latest.outcomes.map((o) => ({ code: o.code, description: o.description })) : [{ code: '', description: '' }]);
    setNote('');
    setError(null);
  };

  const canSave = !!draft && draft.length > 0 && draft.every((o) => o.description.trim()) && note.trim().length > 0;

  if (isLoading) return <div className="text-xs text-gray-500">Yükleniyor...</div>;

  return (
    <div className="space-y-4">
      {sets.length === 0 && <p className="text-xs text-gray-500">Bu dersin öğrenme çıktısı sürümü yok.</p>}
      {sets.map((s) => (
        <div key={s.id} className="rounded-xl border border-gray-200 bg-white p-3">
          <div className="text-xs font-bold text-gray-900">
            {outcomeVersionLabel(s.versionNo, s.source)}
            <span className="ml-2 font-normal text-gray-500">
              {new Date(s.createdAt).toLocaleDateString('tr-TR')}
              {s.createdByFullName ? ` · ${s.createdByFullName}` : ''}
              {s.note ? ` · ${s.note}` : ''}
            </span>
          </div>
          <ol className="mt-2 space-y-1 text-xs text-gray-700">
            {s.outcomes.map((o) => (
              <li key={o.id}>
                <span className="font-semibold">{o.code}</span> {o.description}
              </li>
            ))}
          </ol>
        </div>
      ))}

      {canEdit && !draft && (
        <button type="button" className={secondaryButtonClass} onClick={startDraft}>
          <Plus className="w-3.5 h-3.5" />
          Elle yeni sürüm
        </button>
      )}

      {draft && (
        <div className="rounded-xl border border-amber-200 bg-amber-50/40 p-3 space-y-3">
          <Alert kind="error" message={error} />
          {draft.map((o, idx) => (
            <div key={idx} className="flex gap-2">
              <input
                aria-label={`Çıktı ${idx + 1} kodu`}
                value={o.code}
                maxLength={20}
                placeholder={`DÖÇ${idx + 1}`}
                onChange={(e) => setDraft(draft.map((d, i) => (i === idx ? { ...d, code: e.target.value } : d)))}
                className={`${inputClass} w-24`}
              />
              <input
                aria-label={`Çıktı ${idx + 1} açıklaması`}
                value={o.description}
                maxLength={1000}
                onChange={(e) => setDraft(draft.map((d, i) => (i === idx ? { ...d, description: e.target.value } : d)))}
                className={inputClass}
              />
              <button
                type="button"
                aria-label={`Çıktı ${idx + 1} sil`}
                disabled={draft.length === 1}
                onClick={() => setDraft(draft.filter((_, i) => i !== idx))}
                className="text-red-500 hover:text-red-700 disabled:opacity-30"
              >
                <Trash2 className="w-4 h-4" />
              </button>
            </div>
          ))}
          <button
            type="button"
            className={secondaryButtonClass}
            onClick={() => setDraft([...draft, { code: '', description: '' }])}
          >
            <Plus className="w-3.5 h-3.5" />
            Çıktı ekle
          </button>
          <Field label="Sürüm notu (zorunlu)" htmlFor={`outcome-note-${courseId}`}>
            <input
              id={`outcome-note-${courseId}`}
              value={note}
              maxLength={500}
              onChange={(e) => setNote(e.target.value)}
              className={inputClass}
            />
          </Field>
          <div className="flex justify-end gap-2">
            <button type="button" className={secondaryButtonClass} onClick={() => setDraft(null)}>
              Vazgeç
            </button>
            <button
              type="button"
              className={primaryButtonClass}
              disabled={!canSave || createMutation.isPending}
              onClick={() => createMutation.mutate()}
            >
              {createMutation.isPending ? 'Kaydediliyor...' : 'Yeni sürümü kaydet'}
            </button>
          </div>
        </div>
      )}
    </div>
  );
};
```

- [ ] **Step 2: Type check**

Run: `npx tsc -b 2>&1 | grep "OutcomeSetHistory"`
Expected: no output.

---

### Task 7: Department panel — catalog tab

**Files:**
- Modify: `src/pages/DepartmentPanelPage.tsx` (`CatalogSection`, lines ~575–807; imports)

- [ ] **Step 1: Remove the old lookup**
- Delete the `outcomes` state, `bolognaMutation`, the "Bologna'dan getir" button (keep the code `<input>` alone inside `Field`), and the `{outcomes && (...)}` block.
- Delete `setOutcomes(null)` calls in `openEditor` and the code input's `onChange`.
- Remove `Sparkles` from the lucide import.

- [ ] **Step 2: Add data, state and the start mutation at the top of `CatalogSection`**

```tsx
  const navigate = useNavigate();
  const [expanded, setExpanded] = useState<number | null>(null);
  const selectedDept = departmentId === 'ALL' ? null : departmentId;

  const { data: allDepartments = [] } = useQuery({ queryKey: ['departments'], queryFn: () => departmentsApi.list() });
  const deptInfo = allDepartments.find((d) => d.id === selectedDept);

  const { data: currentImport } = useQuery({
    queryKey: ['bologna-import-current', selectedDept],
    queryFn: () => bolognaImportsApi.current(selectedDept!),
    enabled: selectedDept !== null && scopeIds.has(selectedDept),
  });

  const startImportMutation = useMutation({
    mutationFn: () => bolognaImportsApi.start(selectedDept!),
    onSuccess: (s) => navigate(`/department/bologna-imports/${s.id}`),
    onError: (err) => {
      const existing = getErrorCode(err) === 'IMPORT_IN_PROGRESS' ? getConflictBatchId(err) : undefined;
      if (existing) navigate(`/department/bologna-imports/${existing}`);
      else setError(extractErrorMessage(err, "Bologna'dan liste alınamadı."));
    },
  });
```

Move the existing `const scopeIds = ...` line above this block, because the query below uses it.

`GET /departments` is open to every signed-in user, so a department head can read the program id as well.

Add imports:
- `bolognaImportsApi`, `getConflictBatchId`, `getErrorCode` from `../api/client`.
- `OutcomeSetHistory` from `../components/bologna/OutcomeSetHistory`.
- `COURSE_TYPE_LABELS`, `outcomeVersionLabel` from `../lib/bologna`.
- `ChevronDown`, `ChevronUp`, `RefreshCw` from `lucide-react`.

- [ ] **Step 3: Header action, warnings and banner**

Replace the `actions` of `SectionHeader` with:

```tsx
        actions={
          <div className="flex gap-2">
            <button
              type="button"
              className={secondaryButtonClass}
              disabled={!deptInfo?.bolognaProgramId || startImportMutation.isPending || !!currentImport}
              title={selectedDept === null ? 'Önce bir bölüm seçin.' : undefined}
              onClick={() => startImportMutation.mutate()}
            >
              <RefreshCw className="w-4 h-4" />
              {startImportMutation.isPending ? 'Liste alınıyor...' : "Bologna'dan güncelle"}
            </button>
            <button type="button" onClick={() => openEditor('new')} className={primaryButtonClass}>
              <Plus className="w-4 h-4" />
              Yeni Ders
            </button>
          </div>
        }
```

Directly under the existing error `Alert`, add:

```tsx
      {deptInfo && !deptInfo.bolognaProgramId && (
        <div className="mb-4 rounded-xl border border-amber-200 bg-amber-50 px-4 py-3 text-xs text-amber-900">
          Bu bölüm için Bologna program kimliği tanımlı değil, Dekanlığa başvurun.
        </div>
      )}
      {deptInfo?.bolognaSyncedAt && (
        <p className="mb-3 text-[11px] text-gray-500">
          Son Bologna eşitlemesi: {new Date(deptInfo.bolognaSyncedAt).toLocaleString('tr-TR')}
        </p>
      )}
      {currentImport && (
        <div className="mb-4 flex items-center justify-between rounded-xl border border-blue-200 bg-blue-50 px-4 py-3 text-xs text-blue-900">
          <span>
            Devam eden aktarım var ({currentImport.startedByFullName},{' '}
            {new Date(currentImport.startedAt).toLocaleString('tr-TR')}).
          </span>
          <button
            type="button"
            className={secondaryButtonClass}
            onClick={() => navigate(`/department/bologna-imports/${currentImport.id}`)}
          >
            Aktarımı aç
          </button>
        </div>
      )}
```

- [ ] **Step 4: Table columns and expandable row**

Replace the header row with:

```tsx
            <tr>
              <th className={thClass} />
              <th className={thClass}>Kod</th>
              <th className={thClass}>Ders</th>
              <th className={thClass}>Bölüm</th>
              <th className={thClass}>Yarıyıl</th>
              <th className={thClass}>Kredi / AKTS</th>
              <th className={thClass}>Z/S</th>
              <th className={thClass}>Çıktı sürümü</th>
              <th className={thClass}>Açılış</th>
              <th className={thClass} />
            </tr>
```

Change both `colSpan={6}` to `colSpan={10}`. Replace the body of `courses.map(...)` with:

```tsx
            {courses.map((c) => (
              <React.Fragment key={c.id}>
                <tr className={c.isActiveInCatalog === false ? 'opacity-60' : undefined}>
                  <td className={tdClass}>
                    <button
                      type="button"
                      aria-label={`${c.courseCode} ayrıntıları`}
                      aria-expanded={expanded === c.id}
                      onClick={() => setExpanded(expanded === c.id ? null : c.id)}
                    >
                      {expanded === c.id ? <ChevronUp className="w-4 h-4" /> : <ChevronDown className="w-4 h-4" />}
                    </button>
                  </td>
                  <td className={`${tdClass} font-semibold`}>{c.courseCode}</td>
                  <td className={tdClass}>
                    {c.courseName}
                    {c.isActiveInCatalog === false && (
                      <span className="ml-2 rounded-md bg-gray-200 px-1.5 py-0.5 text-[10px] font-semibold text-gray-700">
                        Katalogda yok
                      </span>
                    )}
                  </td>
                  <td className={tdClass}>{c.departmentName}</td>
                  <td className={tdClass}>{c.semester ?? '—'}</td>
                  <td className={tdClass}>
                    {c.credit ?? '—'} / {c.ects ?? '—'}
                  </td>
                  <td className={tdClass}>{c.courseType ? COURSE_TYPE_LABELS[c.courseType] : '—'}</td>
                  <td className={tdClass}>{outcomeVersionLabel(c.latestOutcomeVersionNo, c.latestOutcomeSource)}</td>
                  <td className={tdClass}>{c.offeringCount}</td>
                  <td className={tdClass}>
                    {scopeIds.has(c.departmentId) && (
                      <button type="button" onClick={() => openEditor(c)} className={secondaryButtonClass}>
                        <Pencil className="w-3.5 h-3.5" />
                        Düzenle
                      </button>
                    )}
                  </td>
                </tr>
                {expanded === c.id && (
                  <tr>
                    <td className={`${tdClass} bg-gray-50/60`} colSpan={10}>
                      <OutcomeSetHistory courseId={c.id} canEdit={scopeIds.has(c.departmentId)} />
                    </td>
                  </tr>
                )}
              </React.Fragment>
            ))}
```

- [ ] **Step 5: Type check**

Run: `npx tsc -b 2>&1 | grep "DepartmentPanelPage"`
Expected: no output.

---

### Task 8: Faculty panel — Bologna program id

**Files:**
- Modify: `src/pages/FacultyPanelPage.tsx` (`DepartmentsSection`, lines ~247–378)

- [ ] **Step 1: Form state**

Replace the `form` state and `openEditor` with:

```tsx
  const [form, setForm] = useState({ code: '', name: '', isActive: true, bolognaProgramId: '' });
```

```tsx
  const openEditor = (dept: DepartmentDto | 'new') => {
    setError(null);
    setForm(
      dept === 'new'
        ? { code: '', name: '', isActive: true, bolognaProgramId: '' }
        : { code: dept.code, name: dept.name, isActive: dept.isActive, bolognaProgramId: dept.bolognaProgramId ?? '' }
    );
    setEditing(dept);
  };
```

In `saveMutation.mutationFn`, send `{ ...form, bolognaProgramId: form.bolognaProgramId.trim() || null }` to both `update` and `create`.

- [ ] **Step 2: Form field (after "Bölüm Adı")**

```tsx
            <Field label="Bologna program kimliği" htmlFor="dept-bologna">
              <input
                id="dept-bologna"
                maxLength={200}
                pattern="[a-z0-9_\-]+"
                placeholder="teknoloji-bilgisayar_muhendisligi-bilgisayar_muhendisligi-lisans"
                value={form.bolognaProgramId}
                onChange={(e) => setForm({ ...form, bolognaProgramId: e.target.value.trim().toLowerCase() })}
                className={inputClass}
              />
              <p className="mt-1 text-[11px] text-gray-500">
                bologna.selcuk.edu.tr/tr/Dersler/<strong>kimlik</strong> adresindeki son bölüm.
              </p>
            </Field>
```

- [ ] **Step 3: Table column**

Add `<th className={thClass}>Bologna</th>` before the empty last header. Add the matching cell before the action cell:

```tsx
                <td className={tdClass}>
                  {d.bolognaProgramId ? (
                    <span title={d.bolognaProgramId}>
                      Tanımlı
                      {d.bolognaSyncedAt && (
                        <span className="block text-[11px] text-gray-500">
                          Son eşitleme: {new Date(d.bolognaSyncedAt).toLocaleDateString('tr-TR')}
                        </span>
                      )}
                    </span>
                  ) : (
                    <span className="text-gray-400">Tanımsız</span>
                  )}
                </td>
```

Change the loading row's `colSpan={5}` to `colSpan={6}`.

- [ ] **Step 4: Type check**

Run: `npx tsc -b 2>&1 | grep "FacultyPanelPage"`
Expected: no output.

---

### Task 9: Exam wizard step 5 (TDD)

**Files:**
- Create: `src/components/OutcomeMappingStep.tsx`
- Modify: `src/pages/ExamWizardPage.tsx`
- Test: `src/__tests__/bologna.test.tsx`

- [ ] **Step 1: Add the failing tests**

Add `import { OutcomeMappingStep } from '../components/OutcomeMappingStep';` and append:

```tsx
describe('Sınav sihirbazı 5. adım (OutcomeMappingStep)', () => {
  const outcomes = [
    { id: 11, code: 'DÖÇ1', orderNo: 1, description: 'Limit ve süreklilik kavramlarını açıklar.', mappedQuestionNumbers: [1] },
  ];

  it('Çıktı metni salt okunurdur: metin kutusu, ekleme ve silme yoktur', () => {
    render(<OutcomeMappingStep outcomes={outcomes} mappings={{ 11: [1] }} questionCount={3} onChange={() => {}} />);
    expect(screen.getByText('Limit ve süreklilik kavramlarını açıklar.')).toBeInTheDocument();
    expect(screen.queryByRole('textbox')).toBeNull();
    expect(screen.queryByRole('button', { name: /çıktı ekle|sil/i })).toBeNull();
  });

  it('Soru düğmesi eşlemeyi değiştirir', () => {
    let next: Record<number, number[]> | null = null;
    render(<OutcomeMappingStep outcomes={outcomes} mappings={{ 11: [1] }} questionCount={3} onChange={(m) => (next = m)} />);
    fireEvent.click(screen.getByRole('button', { name: 'S2' }));
    expect(next).toEqual({ 11: [1, 2] });
  });

  it('Çıktı yoksa bölüm başkanına yönlendiren mesaj görünür', () => {
    render(<OutcomeMappingStep outcomes={[]} mappings={{}} questionCount={3} onChange={() => {}} />);
    expect(screen.getByText(/öğrenme çıktısı tanımlı değil, bölüm başkanınıza başvurun/i)).toBeInTheDocument();
  });
});
```

- [ ] **Step 2: Run to verify failure**

Run: `npx vitest run src/__tests__/bologna.test.tsx`
Expected: FAIL. `OutcomeMappingStep` cannot be resolved.

- [ ] **Step 3: Implement the component**

```tsx
// src/components/OutcomeMappingStep.tsx
import React from 'react';
import { toggleQuestion, type MappingState } from '../lib/outcomeMapping';
import type { LearningOutcomeDto } from '../types';

interface Props {
  outcomes: LearningOutcomeDto[];
  mappings: MappingState;
  questionCount: number;
  onChange: (next: MappingState) => void;
}

/** Wizard step 5: outcomes come from the offering's pinned version and are read-only; only question mapping is edited. */
export const OutcomeMappingStep: React.FC<Props> = ({ outcomes, mappings, questionCount, onChange }) => {
  if (outcomes.length === 0) {
    return (
      <div className="rounded-xl border border-amber-200 bg-amber-50 px-4 py-3 text-xs text-amber-900">
        Bu dersin öğrenme çıktısı tanımlı değil, bölüm başkanınıza başvurun.
      </div>
    );
  }

  return (
    <div className="space-y-4">
      {outcomes.map((o) => {
        const mapped = mappings[o.id] ?? [];
        return (
          <div key={o.id} className="border border-gray-200 rounded-xl p-4 space-y-3 bg-gray-50/40">
            <p className="text-xs text-gray-800">
              <span className="font-bold text-gray-900 mr-1.5">{o.code}</span>
              {o.description}
            </p>
            <div className="flex flex-wrap gap-1.5">
              {Array.from({ length: questionCount }, (_, i) => i + 1).map((qNo) => {
                const on = mapped.includes(qNo);
                return (
                  <button
                    key={qNo}
                    type="button"
                    aria-pressed={on}
                    onClick={() => onChange(toggleQuestion(mappings, o.id, qNo))}
                    className={`px-2.5 py-1 rounded-lg text-[11px] font-semibold ${
                      on ? 'bg-[#F5C518] text-gray-900' : 'bg-white border border-gray-200 text-gray-500'
                    }`}
                  >
                    S{qNo}
                  </button>
                );
              })}
            </div>
          </div>
        );
      })}
    </div>
  );
};
```

- [ ] **Step 4: Run the tests**

Run: `npx vitest run src/__tests__/bologna.test.tsx`
Expected: PASS.

- [ ] **Step 5: Wire it into `ExamWizardPage.tsx`**
- Replace the `outcomes` state (lines ~100–114, including `bolognaSourceInfo`) with:

```tsx
  // Step 5 state: outcome id → question numbers (texts are read-only, from the offering's version)
  const [mappings, setMappings] = useState<MappingState>({});
```

- Replace the `savedOutcomes` effect (lines ~301–310) with:

```tsx
  useEffect(() => {
    if (savedOutcomes) setMappings(toMappingState(savedOutcomes));
  }, [savedOutcomes]);
```

- Delete `fetchBolognaOutcomesMutation` (lines ~486–521).
- In `completeExamMutation`, use `mutationFn: () => examsApi.completeExam(numericExamId, toMappingPayload(mappings), questionCount)`.
- In both question-count handlers of step 5 (the number input and the quick-pick buttons), replace the `setOutcomes((prev) => prev.map(...))` call with `setMappings((prev) => clampMappings(prev, nextCount))`. In the quick-pick handler, use `cnt` in place of `nextCount`.
- Replace everything from the `<div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4">` header (line ~2007) through the end of `{outcomes.map(...)}`'s wrapping `<div className="space-y-4">` (line ~2125) with:

```tsx
              <div>
                <h2 className="text-lg font-bold text-gray-900">Öğrenme Çıktıları</h2>
                <p className="text-xs text-gray-500 mt-1">
                  Çıktılar ders açılışının bağlı olduğu sürümden gelir ve burada değiştirilemez. Her çıktıyı ölçen soruları
                  işaretleyin.
                </p>
              </div>

              <OutcomeMappingStep
                outcomes={savedOutcomes ?? []}
                mappings={mappings}
                questionCount={questionCount}
                onChange={setMappings}
              />
```

- Add imports: `OutcomeMappingStep` from `../components/OutcomeMappingStep`; `clampMappings`, `toMappingPayload`, `toMappingState`, `type MappingState` from `../lib/outcomeMapping`.
- Remove the icons that are no longer used (likely `Sparkles` and `Trash2`; `tsc` lists them).

- [ ] **Step 6: Type check and run all tests**

Run: `npx tsc -b`
Expected: no errors (this is the last file from Task 2 Step 7).

Run: `npm test`
Expected: all green.

---

### Task 10: Offering page banner (TDD)

**Files:**
- Create: `src/components/OutcomeSetUpgradeBanner.tsx`
- Modify: `src/pages/OfferingDetailPage.tsx`
- Test: `src/__tests__/bologna.test.tsx`

- [ ] **Step 1: Add the failing tests**

Add the imports:

```tsx
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { OutcomeSetUpgradeBanner } from '../components/OutcomeSetUpgradeBanner';
```

Append:

```tsx
describe('Sürüm bandı görünürlüğü (OutcomeSetUpgradeBanner)', () => {
  const offering = { id: 5, courseId: 7, termStatus: 'Active' as TermStatus, outcomeSetVersionNo: 1, latestOutcomeSetVersionNo: 2 };
  const renderBanner = (canUpgrade: boolean, o = offering) =>
    render(
      <QueryClientProvider client={new QueryClient()}>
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
});
```

The responsible / assistant / head / Closed matrix of the spec is covered in two places: by the capability tests in Task 3, and by these render tests, which take the capability as input.

- [ ] **Step 2: Run to verify failure**

Run: `npx vitest run src/__tests__/bologna.test.tsx`
Expected: FAIL. `OutcomeSetUpgradeBanner` cannot be resolved.

- [ ] **Step 3: Implement**

```tsx
// src/components/OutcomeSetUpgradeBanner.tsx
import React, { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { AlertTriangle } from 'lucide-react';
import { Alert, Modal, primaryButtonClass, secondaryButtonClass } from './PanelShell';
import { catalogCoursesApi, extractErrorMessage, offeringsApi } from '../api/client';
import { outcomeSetUpgrade } from '../lib/access';
import { diffOutcomes } from '../lib/bologna';
import type { TermStatus } from '../types';

interface Props {
  offering: {
    id: number;
    courseId: number;
    termStatus: TermStatus;
    outcomeSetVersionNo?: number | null;
    latestOutcomeSetVersionNo?: number | null;
  };
  /** From `getOfferingCapabilities(...).canUpgradeOutcomeSet`. */
  canUpgrade: boolean;
}

/** "Öğrenme çıktıları güncellendi (vN → vM)" band for Active-term offerings (spec K2, §10). */
export const OutcomeSetUpgradeBanner: React.FC<Props> = ({ offering, canUpgrade }) => {
  const queryClient = useQueryClient();
  const [showDiff, setShowDiff] = useState(false);
  const [confirm, setConfirm] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const upgrade = outcomeSetUpgrade(offering);
  const visible = canUpgrade && offering.termStatus === 'Active' && upgrade !== null;

  const { data: sets = [] } = useQuery({
    queryKey: ['outcome-sets', offering.courseId],
    queryFn: () => catalogCoursesApi.listOutcomeSets(offering.courseId),
    enabled: visible && showDiff,
  });

  const upgradeMutation = useMutation({
    mutationFn: () => offeringsApi.upgradeOutcomeSet(offering.id),
    onSuccess: () => {
      setConfirm(false);
      queryClient.invalidateQueries({ queryKey: ['offering', offering.id] });
      queryClient.invalidateQueries({ queryKey: ['offerings'] });
      queryClient.invalidateQueries({ queryKey: ['exam-outcomes'] });
    },
    onError: (err) => {
      setConfirm(false);
      setError(extractErrorMessage(err, 'Yeni sürüme geçilemedi.'));
    },
  });

  if (!visible || !upgrade) return null;

  const from = sets.find((s) => s.versionNo === upgrade.from)?.outcomes.map((o) => o.description) ?? [];
  const to = sets.find((s) => s.versionNo === upgrade.to)?.outcomes.map((o) => o.description) ?? [];

  return (
    <div className="mb-5 rounded-xl border border-amber-200 bg-amber-50 px-4 py-3 text-xs text-amber-900 space-y-3">
      <Alert kind="error" message={error} onClose={() => setError(null)} />
      <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-2">
        <span className="flex items-center gap-1.5 font-semibold">
          <AlertTriangle className="w-4 h-4" />
          Öğrenme çıktıları güncellendi ({upgrade.from ? `v${upgrade.from}` : 'sürüm yok'} → v{upgrade.to})
        </span>
        <div className="flex gap-2">
          <button type="button" className={secondaryButtonClass} onClick={() => setShowDiff((v) => !v)}>
            {showDiff ? 'Farkı gizle' : 'Farkı gör'}
          </button>
          <button type="button" className={primaryButtonClass} onClick={() => setConfirm(true)}>
            Yeni sürüme geç
          </button>
        </div>
      </div>
      {showDiff && (
        <ul className="space-y-1">
          {diffOutcomes(from, to).map((row, i) => (
            <li
              key={i}
              data-status={row.status}
              className={
                row.status === 'added'
                  ? 'rounded bg-emerald-50 px-2 py-1 text-emerald-800'
                  : row.status === 'removed'
                  ? 'rounded bg-red-50 px-2 py-1 text-red-700 line-through'
                  : 'px-2 py-1 text-gray-700'
              }
            >
              {row.text}
            </li>
          ))}
        </ul>
      )}
      {confirm && (
        <Modal title="Yeni çıktı sürümüne geç" onClose={() => setConfirm(false)}>
          <p className="text-xs text-gray-700">
            Bu ders açılışı v{upgrade.to} sürümüne geçecek. Açılıştaki sınavların soru–çıktı eşlemeleri silinir ve 5. adımda
            yeniden yapılması gerekir. Eski eşlemeler denetim kaydında saklanır.
          </p>
          <div className="flex justify-end gap-2 pt-4">
            <button type="button" className={secondaryButtonClass} onClick={() => setConfirm(false)}>
              Vazgeç
            </button>
            <button
              type="button"
              className={primaryButtonClass}
              disabled={upgradeMutation.isPending}
              onClick={() => upgradeMutation.mutate()}
            >
              {upgradeMutation.isPending ? 'Geçiliyor...' : 'Onayla ve geç'}
            </button>
          </div>
        </Modal>
      )}
    </div>
  );
};
```

- [ ] **Step 4: Render it in `OfferingDetailPage.tsx`**

Right after the read-only/lock notice block (before `<div role="tablist" ...>`), add:

```tsx
      <OutcomeSetUpgradeBanner offering={offering} canUpgrade={capabilities.canUpgradeOutcomeSet} />
```

Add the import `import { OutcomeSetUpgradeBanner } from '../components/OutcomeSetUpgradeBanner';`.

- [ ] **Step 5: Run tests and type check**

Run: `npx vitest run src/__tests__/bologna.test.tsx && npx tsc -b`
Expected: PASS, no type errors.

---

### Task 11: Audit labels

**Files:**
- Modify: `src/pages/AuditLogsPage.tsx:9-28`

- [ ] **Step 1: Add the entries to `AUDIT_ACTION_LABELS`**

```ts
  BolognaImportApplied: 'Bologna aktarımı uygulandı',
  OutcomeSetCreated: 'Öğrenme çıktısı sürümü oluşturuldu',
  OfferingOutcomeSetUpgraded: 'Açılış yeni çıktı sürümüne geçti',
  CatalogCourseDeactivated: 'Katalog dersi pasifleştirildi',
```

- [ ] **Step 2: Type check**

Run: `npx tsc -b`
Expected: no errors.

---

### Task 12: Verification

- [ ] **Step 1: Leftover check**

Run: `grep -rn "bologna-proxy\|lookupBolognaOutcomes\|getBolognaOutcomes\|BolognaCourseOutcomesResponse\|bologna-outcomes" src vite.config.ts nginx.conf`
Expected: no output.

- [ ] **Step 2: Full build and tests**

Run: `npm run build && npm test`
Expected: the build succeeds and all Vitest tests pass.

Run (repo root): `dotnet test backend.tests/SelcukSDS.Tests.csproj`
Expected: all green (unchanged by this plan, run as a guard).

- [ ] **Step 3: Live end-to-end tour (Playwright MCP, live Bologna site)**

Start the stack:
- `docker compose up -d postgres`
- `cd backend && dotnet run`
- `cd frontend && npm run dev`

Use the demo accounts from the seed. Check the e-mails/passwords in `backend/Data/DbSeeder.cs` first. Then:
1. **Dekanlık:** Dekanlık Paneli → Bölümler → BM → set the program id `teknoloji-bilgisayar_muhendisligi-bilgisayar_muhendisligi-lisans` → save. The table shows "Tanımlı".
2. **BM head:** Bölüm Paneli → Katalog Dersler → "Bologna'dan güncelle".
   - The progress bar runs to 118/118 and the comparison opens.
   - Tab counts are shown. Expand `3301151`: 6 outcomes, all green (new course).
   - If some details failed, check both "tekrar dene" and "dışarıda bırakıp devam et". Skipped rows appear with a disabled checkbox and a warning.
3. Approve 2–3 rows in "Yeni" and one in "Değişen" if any. Apply. The result message appears.
   - The catalog shows the new columns with "v1 · Bologna".
   - Expanding a row shows the history.
4. **Manual version:** on one of the imported courses, "Elle yeni sürüm" → change one text, enter a note → save. The column shows "v2 · Elle".
5. **Banner:** open an Active-term offering of that course (create one in Bölüm Paneli → Ders Açılışları if needed; a newly created offering is pinned to the latest version, so first create the offering, then add the manual version).
   - As the responsible teacher, the banner "v1 → v2" appears. "Farkı gör" shows the changed line.
   - "Yeni sürüme geç" → confirm. The banner disappears.
   - As the assistant, the banner is not shown.
6. **Wizard step 5** of an exam in that offering: texts are plain text, with no add/delete buttons. Toggle questions, complete. The analysis page shows the outcome success rates.
7. **Clean-up:** none of the seed terms are advanced. Imported courses stay in the dev DB. Tell the user what was created.

Record any failure with the console/network output (`browser_console_messages`, `browser_network_requests`) instead of claiming success.

---

## Self-review notes

- **Spec coverage (§10):**
  - Department program id + last sync → Task 8.
  - Head warning when the id is missing → Task 7 Step 3.
  - Catalog button, columns (Yarıyıl, AKTS, Z/S, Çıktı sürümü, "Katalogda yok") and old lookup removal → Task 7.
  - Row details: history + manual version → Tasks 6–7.
  - Import view: progress, cancel, retry failed, skip failed (K6) → Tasks 2 and 5.
  - Comparison: tabs, checkbox, field diff, outcome diff, bulk approve/reject → Tasks 4–5.
  - Apply dialog → Task 5 (see the deviation above).
  - In-progress banner → Task 7.
  - Offering banner + diff + upgrade warning → Task 10.
  - Wizard step 5 read-only + empty message → Task 9.
  - Audit labels (§9) → Task 11.
- **§12 Vitest:**
  - Comparison diff → Task 4.
  - Banner visibility (responsible/assistant/head/Closed) → Tasks 3 and 10.
  - Step 5 read-only → Task 9.
- **§12 Playwright** → Task 12 Step 3.
- **Removal of `/bologna-proxy` and the browser-side parser** (decision K1) → Task 2, checked in Task 12 Step 1.
- **Type names** used across tasks:
  - `MappingState`, `toMappingState`, `toggleQuestion`, `clampMappings`, `toMappingPayload` (Task 3, used in Task 9).
  - `outcomeSetUpgrade`, `canUpgradeOutcomeSet` (Task 3, used in Task 10).
  - `nextFetchAction`, `fetchProgress`, `isDecidable` (Task 3, used in Task 5).
  - `getConflictBatchId` (Task 2, used in Task 7).
