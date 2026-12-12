import React, { useEffect, useMemo, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { CalendarCheck, Download, RotateCcw } from 'lucide-react';
import { AppLayout } from '../components/AppLayout';
import { Alert, Card, SectionHeader, primaryButtonClass, secondaryButtonClass, tdClass, thClass } from '../components/PanelShell';
import { TermSetupTable } from '../components/bologna/TermSetupTable';
import { bolognaTermSetupApi, departmentsApi, extractErrorMessage, termsApi } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { TERM_STATUS_LABELS, pickDefaultTerm } from '../lib/access';
import { initialSelection, runInChunks } from '../lib/termSetup';
import type { TermSetupPreviewDto, TermSetupResultItemDto } from '../types';

/** Courses sent per setup request (the API accepts at most 20). */
export const TERM_SETUP_CHUNK_SIZE = 10;

const selectClass =
  'rounded-xl border border-gray-200 bg-white px-3.5 py-2 text-xs font-medium focus:outline-none focus:ring-2 focus:ring-[#F5C518]';

/** "Dönemi Bologna'dan Başlat": the head opens the whole term from the Bologna list in one go. */
export const BolognaTermSetupPage: React.FC = () => {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [searchParams] = useSearchParams();
  const { profile, isFacultyManagement } = useAuth();

  const { data: allDepartments = [] } = useQuery({ queryKey: ['departments'], queryFn: () => departmentsApi.list() });
  const departments = useMemo(
    () =>
      isFacultyManagement
        ? allDepartments.map((d) => ({ id: d.id, name: d.name }))
        : (profile?.headOfDepartments ?? []).map((d) => ({ id: d.id, name: d.name })),
    [isFacultyManagement, allDepartments, profile]
  );
  const initialDept = Number(searchParams.get('departmentId')) || null;
  const [departmentId, setDepartmentId] = useState<number | null>(initialDept);
  useEffect(() => {
    if (departmentId === null && departments.length > 0) setDepartmentId(departments[0].id);
  }, [departments, departmentId]);

  const { data: terms = [] } = useQuery({ queryKey: ['terms'], queryFn: () => termsApi.list() });
  const writableTerms = terms.filter((t) => t.status === 'Draft' || t.status === 'Active');
  const [termId, setTermId] = useState<number | null>(null);
  useEffect(() => {
    if (termId === null && writableTerms.length > 0) setTermId(pickDefaultTerm(writableTerms)?.id ?? writableTerms[0].id);
  }, [writableTerms, termId]);

  const [preview, setPreview] = useState<TermSetupPreviewDto | null>(null);
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [error, setError] = useState<string | null>(null);
  const [progress, setProgress] = useState<{ done: number; total: number } | null>(null);
  const [results, setResults] = useState<TermSetupResultItemDto[] | null>(null);
  const [saving, setSaving] = useState(false);

  const previewMutation = useMutation({
    mutationFn: () => bolognaTermSetupApi.preview(departmentId!, termId!),
    onSuccess: (data) => {
      setError(null);
      setResults(null);
      setPreview(data);
      setSelected(initialSelection(data.courses));
    },
    onError: (err) => setError(extractErrorMessage(err, "Bologna'dan ders listesi alınamadı.")),
  });

  const save = async (ids: string[]) => {
    if (departmentId === null || termId === null || ids.length === 0) return;
    setSaving(true);
    setError(null);
    setProgress({ done: 0, total: ids.length });
    const { results: chunkResults, failedChunks } = await runInChunks(
      ids,
      TERM_SETUP_CHUNK_SIZE,
      async (chunk) => (await bolognaTermSetupApi.setup(departmentId, termId, chunk)).results,
      (done) => setProgress({ done, total: ids.length })
    );
    const networkFailures: TermSetupResultItemDto[] = failedChunks.flatMap(({ ids: failedIds, error: err }) =>
      failedIds.map((id) => ({
        bolognaCourseId: id,
        code: preview?.courses.find((c) => c.bolognaCourseId === id)?.code,
        status: 'Failed' as const,
        userCreated: false,
        error: extractErrorMessage(err, 'İstek başarısız oldu.'),
      }))
    );
    // A retry replaces the earlier rows of the same courses.
    const fresh = [...chunkResults, ...networkFailures];
    setResults((prev) => [...(prev ?? []).filter((r) => !ids.includes(r.bolognaCourseId)), ...fresh]);
    // Opened courses become "Zaten açık" in the list so a second save does not resend them.
    const opened = new Set(fresh.filter((r) => r.status !== 'Failed').map((r) => r.bolognaCourseId));
    setPreview((prev) =>
      prev && {
        ...prev,
        courses: prev.courses.map((c) => (opened.has(c.bolognaCourseId) ? { ...c, alreadyOffered: true } : c)),
      }
    );
    setSaving(false);
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['catalog-courses'] }),
      queryClient.invalidateQueries({ queryKey: ['offerings'] }),
      queryClient.invalidateQueries({ queryKey: ['users'] }),
      queryClient.invalidateQueries({ queryKey: ['user-directory'] }),
    ]);
  };

  const courseName = (id: string) => preview?.courses.find((c) => c.bolognaCourseId === id)?.name ?? '';
  const created = results?.filter((r) => r.status === 'Created') ?? [];
  const already = results?.filter((r) => r.status === 'AlreadyOffered') ?? [];
  const failed = results?.filter((r) => r.status === 'Failed') ?? [];
  const createdUsers = [...new Set(created.filter((r) => r.userCreated).map((r) => r.responsibleFullName ?? ''))].filter(Boolean);
  const selectedIds = preview?.courses.filter((c) => !c.alreadyOffered && selected.has(c.bolognaCourseId)).map((c) => c.bolognaCourseId) ?? [];

  return (
    <AppLayout
      breadcrumbs={[
        { label: 'Sınav Değerlendirme Sistemi', to: '/dashboard' },
        { label: 'Bölüm Paneli', to: '/department' },
        { label: "Dönemi Bologna'dan Başlat" },
      ]}
    >
      <SectionHeader
        title="Dönemi Bologna'dan Başlat"
        description="Dönemin tüm derslerini Bologna'dan getirin, bu dönem açılmayacak olanların işaretini kaldırın ve kaydedin. Dersler katalog ve öğrenme çıktılarıyla birlikte açılır; Bologna\'daki koordinatör sorumlu, dersin diğer öğretim elemanları yardımcı olarak atanır."
      />
      <Alert kind="error" message={error} onClose={() => setError(null)} />

      <Card className="p-5 mb-5">
        <div className="flex flex-wrap items-end gap-3">
          {departments.length > 1 && (
            <label className="text-xs font-semibold text-gray-700 flex flex-col gap-1">
              Bölüm
              <select
                aria-label="Bölüm"
                value={departmentId ?? ''}
                onChange={(e) => {
                  setDepartmentId(Number(e.target.value));
                  setPreview(null);
                  setResults(null);
                }}
                className={selectClass}
              >
                {departments.map((d) => (
                  <option key={d.id} value={d.id}>
                    {d.name}
                  </option>
                ))}
              </select>
            </label>
          )}
          <label className="text-xs font-semibold text-gray-700 flex flex-col gap-1">
            Dönem
            <select
              aria-label="Dönem"
              value={termId ?? ''}
              onChange={(e) => {
                setTermId(Number(e.target.value));
                setPreview(null);
                setResults(null);
              }}
              className={selectClass}
            >
              {writableTerms.length === 0 && <option value="">Taslak veya aktif dönem yok</option>}
              {writableTerms.map((t) => (
                <option key={t.id} value={t.id}>
                  {t.label} ({TERM_STATUS_LABELS[t.status]})
                </option>
              ))}
            </select>
          </label>
          <button
            type="button"
            className={secondaryButtonClass}
            disabled={departmentId === null || termId === null || previewMutation.isPending || saving}
            onClick={() => previewMutation.mutate()}
          >
            <Download className="w-4 h-4" />
            {previewMutation.isPending ? 'Liste alınıyor...' : 'Listeyi getir'}
          </button>
        </div>
      </Card>

      {preview && (
        <>
          <div className="mb-3 flex flex-wrap items-center justify-between gap-3">
            <p className="text-sm font-semibold text-gray-900">
              {preview.term.label}: {preview.courses.length} ders listelendi ·{' '}
              <span data-testid="selected-count">{selectedIds.length} ders seçili</span>
            </p>
            <button
              type="button"
              className={primaryButtonClass}
              disabled={saving || selectedIds.length === 0}
              onClick={() => save(selectedIds)}
            >
              <CalendarCheck className="w-4 h-4" />
              Kaydet ve dönemi başlat
            </button>
          </div>

          {progress && (saving || progress.done < progress.total) && (
            <div className="mb-4" role="status">
              <div className="mb-1 text-xs text-gray-700">
                Dersler açılıyor: {progress.done} / {progress.total}
              </div>
              <div className="h-2 w-full rounded-full bg-gray-100">
                <div
                  className="h-2 rounded-full bg-[#FFD600] transition-all"
                  style={{ width: `${progress.total === 0 ? 0 : (progress.done / progress.total) * 100}%` }}
                />
              </div>
            </div>
          )}

          {results && (
            <Card className="p-5 mb-5">
              <h3 className="text-sm font-bold text-gray-900 mb-2">Sonuç</h3>
              <p className="text-xs text-gray-700 mb-3">
                {created.length} ders açıldı, {already.length} ders zaten açıktı, {failed.length} ders başarısız.
              </p>
              {createdUsers.length > 0 && (
                <div className="mb-3 rounded-xl border border-amber-200 bg-amber-50 px-4 py-3 text-xs text-amber-900">
                  <div className="font-semibold mb-1">Oluşturulan kullanıcı hesapları ({createdUsers.length}):</div>
                  <div>{createdUsers.join(', ')}</div>
                  <div className="mt-1">Geçici şifre için Kullanıcılar → Şifre sıfırla.</div>
                </div>
              )}
              <table className="w-full">
                <thead className="border-b border-gray-100">
                  <tr>
                    <th className={thClass}>Kod</th>
                    <th className={thClass}>Ders</th>
                    <th className={thClass}>Durum</th>
                    <th className={thClass}>Sorumlu</th>
                    <th className={thClass}>Not</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-gray-100">
                  {results.map((r) => (
                    <tr key={r.bolognaCourseId}>
                      <td className={`${tdClass} font-semibold`}>{r.code ?? r.bolognaCourseId}</td>
                      <td className={tdClass}>{courseName(r.bolognaCourseId)}</td>
                      <td className={tdClass}>
                        {r.status === 'Created' ? (
                          <span className="text-emerald-700 font-medium">Açıldı</span>
                        ) : r.status === 'AlreadyOffered' ? (
                          <span className="text-gray-600 font-medium">Zaten açık</span>
                        ) : (
                          <span className="text-red-700 font-medium">Başarısız</span>
                        )}
                      </td>
                      <td className={tdClass}>
                        {r.responsibleFullName ?? '—'}
                        {r.userCreated && <span className="ml-1 text-[11px] text-amber-800">(yeni hesap)</span>}
                        {(r.assistantFullNames?.length ?? 0) > 0 && (
                          <span className="block text-[11px] text-gray-500">
                            Yardımcı: {r.assistantFullNames!.join(', ')}
                          </span>
                        )}
                      </td>
                      <td className={`${tdClass} text-gray-600`}>{r.error ?? r.warning ?? ''}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
              <div className="mt-4 flex flex-wrap gap-2">
                {failed.length > 0 && (
                  <button
                    type="button"
                    className={secondaryButtonClass}
                    disabled={saving}
                    onClick={() => save(failed.map((r) => r.bolognaCourseId))}
                  >
                    <RotateCcw className="w-4 h-4" />
                    Başarısızları tekrar dene
                  </button>
                )}
                <button type="button" className={secondaryButtonClass} onClick={() => navigate('/department')}>
                  Bölüm Paneline dön
                </button>
              </div>
            </Card>
          )}

          <TermSetupTable courses={preview.courses} selected={selected} disabled={saving} onChange={setSelected} />
        </>
      )}
    </AppLayout>
  );
};
