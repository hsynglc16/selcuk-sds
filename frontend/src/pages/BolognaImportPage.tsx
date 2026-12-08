// src/pages/BolognaImportPage.tsx
import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import axios from 'axios';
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
import type { ApplyImportResultDto, BolognaImportSummaryDto, ImportChangeKind, ItemDecisionRequest } from '../types';

const TAB_ORDER: ImportChangeKind[] = ['New', 'Changed', 'Removed', 'Unchanged'];
/** Backend limit for one PATCH /items request. */
const MAX_DECISIONS_PER_REQUEST = 500;
/** Consecutive fetch rounds without any progress before the loop gives up. */
const MAX_STALLED_ROUNDS = 2;

const isConflict = (err: unknown) => axios.isAxiosError(err) && err.response?.status === 409;
const tabId = (k: ImportChangeKind) => `bologna-tab-${k}`;
const PANEL_ID = 'bologna-tabpanel';

/** Route element: keyed by batch id so all local state resets when the batch changes. */
export const BolognaImportPage: React.FC = () => {
  const { batchId } = useParams<{ batchId: string }>();
  const id = Number(batchId);
  return <BolognaImportView key={batchId} batchId={id} />;
};

const BolognaImportView: React.FC<{ batchId: number }> = ({ batchId }) => {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [error, setError] = useState<string | null>(null);
  const [summary, setSummary] = useState<BolognaImportSummaryDto | null>(null);
  const [fetching, setFetching] = useState(false);
  const mountedRef = useRef(false);
  /** Generation counter: a loop runs only while it holds the latest generation. Bumping it cancels the loop. */
  const loopGeneration = useRef(0);
  const autoStarted = useRef(false);
  const [tab, setTab] = useState<ImportChangeKind>('New');
  const [approved, setApproved] = useState<Set<number>>(new Set());
  const [confirmApply, setConfirmApply] = useState(false);
  const [result, setResult] = useState<ApplyImportResultDto | null>(null);
  const tabRefs = useRef<Partial<Record<ImportChangeKind, HTMLButtonElement | null>>>({});

  const {
    data: detail,
    refetch,
    error: loadError,
    isFetching: detailFetching,
  } = useQuery({
    queryKey: ['bologna-import', batchId],
    queryFn: () => bolognaImportsApi.get(batchId),
    enabled: Number.isFinite(batchId) && batchId > 0,
  });

  useEffect(() => {
    if (!detail) return;
    setSummary(detail.summary);
    setApproved(new Set(detail.items.filter((i) => i.decision === 'Approved').map((i) => i.id)));
  }, [detail]);

  useEffect(() => {
    mountedRef.current = true;
    // StrictMode remounts: allow the auto-start to run again for the remounted instance.
    autoStarted.current = false;
    return () => {
      mountedRef.current = false;
      loopGeneration.current++;
    };
  }, []);

  const cancelLoop = () => {
    loopGeneration.current++;
    setFetching(false);
  };

  /**
   * Calls fetch-details until nothing is pending. Failed-only rows stop the loop unless `retryFailed`.
   * The loop also stops on cancel/unmount, after MAX_STALLED_ROUNDS rounds without progress, or at the round cap.
   */
  const runFetchLoop = useCallback(
    async (retryFailed: boolean) => {
      if (!summary) return;
      const generation = ++loopGeneration.current;
      const active = () => mountedRef.current && loopGeneration.current === generation;
      setFetching(true);
      setError(null);
      try {
        let current = summary;
        let retryBudget = retryFailed ? Math.ceil(current.failedDetails / 20) : 0;
        const maxRounds = Math.ceil(current.totalItems / 10) + 5;
        let rounds = 0;
        let stalled = 0;
        while (active() && rounds < maxRounds) {
          const action = nextFetchAction(current);
          if (action === 'retry' && retryBudget > 0) {
            retryBudget--;
          } else if (action !== 'fetch') {
            break;
          }
          rounds++;
          await bolognaImportsApi.fetchDetails(batchId, action === 'retry' ? 20 : 10);
          if (!active()) return;
          const next = await bolognaImportsApi.current(current.departmentId);
          if (!active()) return;
          if (!next || next.id !== batchId) {
            // The batch was closed elsewhere (no longer "current").
            break;
          }
          const noProgress =
            next.status === current.status &&
            next.pendingDetails === current.pendingDetails &&
            next.failedDetails === current.failedDetails;
          stalled = noProgress ? stalled + 1 : 0;
          current = next;
          setSummary(next);
          if (stalled >= MAX_STALLED_ROUNDS) break;
        }
      } catch (err) {
        if (active()) setError(extractErrorMessage(err, 'Ders ayrıntıları alınamadı.'));
      } finally {
        if (active()) {
          setFetching(false);
          await refetch();
        }
      }
    },
    [batchId, summary, refetch]
  );

  // Start the loop automatically once, when the page opens on a Fetching batch with pending rows.
  useEffect(() => {
    if (summary && !autoStarted.current && nextFetchAction(summary) === 'fetch') {
      autoStarted.current = true;
      void runFetchLoop(false);
    }
  }, [summary, runFetchLoop]);

  const onConflict = (err: unknown) => {
    if (isConflict(err)) void refetch();
  };

  const discardMutation = useMutation({
    mutationFn: () => bolognaImportsApi.discard(batchId),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['bologna-import-current'] });
      navigate('/department');
    },
    onError: (err) => {
      setError(extractErrorMessage(err, 'Aktarım iptal edilemedi.'));
      onConflict(err);
    },
  });
  const discard = () => {
    cancelLoop();
    discardMutation.mutate();
  };

  const skipFailedMutation = useMutation({
    mutationFn: () => bolognaImportsApi.skipFailed(batchId),
    onSuccess: () => void refetch(),
    onError: (err) => {
      setError(extractErrorMessage(err, 'Başarısız dersler dışarıda bırakılamadı.'));
      onConflict(err);
    },
  });

  const items = useMemo(() => detail?.items ?? [], [detail]);
  const decidable = items.filter(isDecidable);

  const applyMutation = useMutation({
    mutationFn: async () => {
      const decisions: ItemDecisionRequest[] = decidable.map((i) => ({
        itemId: i.id,
        decision: approved.has(i.id) ? 'Approved' : 'Rejected',
      }));
      // Sequential: each PATCH replaces the batch concurrency stamp.
      for (let start = 0; start < decisions.length; start += MAX_DECISIONS_PER_REQUEST) {
        await bolognaImportsApi.decide(batchId, decisions.slice(start, start + MAX_DECISIONS_PER_REQUEST));
      }
      return bolognaImportsApi.apply(batchId);
    },
    onSuccess: (res) => {
      setConfirmApply(false);
      setResult(res);
      queryClient.invalidateQueries({ queryKey: ['catalog-courses'] });
      queryClient.invalidateQueries({ queryKey: ['departments'] });
      queryClient.invalidateQueries({ queryKey: ['bologna-import-current'] });
      // Draft offerings move to the new outcome sets.
      queryClient.invalidateQueries({ queryKey: ['offerings'] });
      queryClient.invalidateQueries({ queryKey: ['offering'] });
      void refetch();
    },
    onError: (err) => {
      setConfirmApply(false);
      setError(extractErrorMessage(err, 'Aktarım uygulanamadı.'));
      onConflict(err);
    },
  });

  const editable = summary?.status === 'Ready' && !detailFetching;
  const toggle = (id: number) => {
    if (!editable) return;
    setApproved((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  };
  const setTabSelection = (value: boolean) =>
    setApproved((prev) => {
      const next = new Set(prev);
      decidable.filter((i) => i.changeKind === tab).forEach((i) => (value ? next.add(i.id) : next.delete(i.id)));
      return next;
    });

  const onTabKeyDown = (e: React.KeyboardEvent<HTMLButtonElement>) => {
    if (e.key !== 'ArrowLeft' && e.key !== 'ArrowRight') return;
    e.preventDefault();
    const index = TAB_ORDER.indexOf(tab);
    const nextIndex = (index + (e.key === 'ArrowRight' ? 1 : -1) + TAB_ORDER.length) % TAB_ORDER.length;
    const nextTab = TAB_ORDER[nextIndex];
    setTab(nextTab);
    tabRefs.current[nextTab]?.focus();
  };

  const breadcrumbs = [
    { label: 'Sınav Değerlendirme Sistemi', to: '/dashboard' },
    { label: 'Bölüm Paneli', to: '/department' },
    { label: "Bologna'dan güncelle" },
  ];
  const loadErrorMessage = loadError ? extractErrorMessage(loadError, 'Aktarım yüklenemedi.') : null;

  if (!summary) {
    return (
      <AppLayout breadcrumbs={breadcrumbs}>
        <Alert kind="error" message={error ?? loadErrorMessage} />
        {!loadError && <div className="h-40 bg-white rounded-2xl border border-gray-100 animate-pulse" />}
      </AppLayout>
    );
  }

  const action = nextFetchAction(summary);
  const progress = fetchProgress(summary);
  const percent = progress.total > 0 ? Math.min(100, Math.max(0, (progress.done / progress.total) * 100)) : 0;
  // The comparison is drawn only from items that match the summary's status (no stale rows after the loop).
  const detailInSync = detail?.summary.status === summary.status;
  const showComparison = (action === 'ready' || summary.status === 'Applied') && detailInSync;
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
      {loadErrorMessage && <Alert kind="error" message={loadErrorMessage} />}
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
          <div
            role="progressbar"
            aria-label="Ders ayrıntıları ilerlemesi"
            aria-valuemin={0}
            aria-valuemax={progress.total}
            aria-valuenow={progress.done}
            className="h-2 rounded-full bg-gray-100 overflow-hidden"
          >
            <div className="h-full bg-[#F5C518] transition-all" style={{ width: `${percent}%` }} />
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
            <button type="button" className={dangerButtonClass} disabled={discardMutation.isPending} onClick={discard}>
              İptal
            </button>
          </div>
        </Card>
      )}

      {(action === 'ready' || summary.status === 'Applied') && !detailInSync && (
        <div className="h-40 bg-white rounded-2xl border border-gray-100 animate-pulse" aria-busy="true" />
      )}

      {showComparison && (
        <>
          <div role="tablist" aria-label="Değişiklik türleri" className="mb-4 flex gap-1 border-b border-gray-200">
            {TAB_ORDER.map((k) => (
              <button
                key={k}
                ref={(el) => {
                  tabRefs.current[k] = el;
                }}
                id={tabId(k)}
                type="button"
                role="tab"
                aria-selected={tab === k}
                aria-controls={PANEL_ID}
                tabIndex={tab === k ? 0 : -1}
                onClick={() => setTab(k)}
                onKeyDown={onTabKeyDown}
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
              <button
                type="button"
                className={secondaryButtonClass}
                disabled={!editable}
                onClick={() => setTabSelection(true)}
              >
                Tümünü onayla
              </button>
              <button
                type="button"
                className={secondaryButtonClass}
                disabled={!editable}
                onClick={() => setTabSelection(false)}
              >
                Tümünü reddet
              </button>
            </div>
          )}

          <div id={PANEL_ID} role="tabpanel" aria-labelledby={tabId(tab)}>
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
          </div>

          {summary.status === 'Ready' && (
            <div className="mt-5 flex justify-end gap-2">
              <button type="button" className={dangerButtonClass} disabled={discardMutation.isPending} onClick={discard}>
                Aktarımı iptal et
              </button>
              <button
                type="button"
                className={primaryButtonClass}
                disabled={!editable}
                onClick={() => setConfirmApply(true)}
              >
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
              disabled={applyMutation.isPending || !editable}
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
