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
  const diffId = `outcome-set-diff-${offering.id}`;

  const {
    data: setsData,
    isPending: setsPending,
    isFetching: setsFetching,
    isError: setsError,
    error: setsErrorValue,
    refetch: refetchSets,
  } = useQuery({
    queryKey: ['outcome-sets', offering.courseId],
    queryFn: () => catalogCoursesApi.listOutcomeSets(offering.courseId),
    enabled: visible && showDiff,
  });

  const sets = setsData ?? [];
  // A retry after an error keeps status 'error' while fetching, so show the loader then too.
  const setsLoading = setsPending || (setsFetching && setsData === undefined);

  const upgradeMutation = useMutation({
    mutationFn: () => offeringsApi.upgradeOutcomeSet(offering.id),
    onMutate: () => setError(null),
    onSuccess: () => {
      setConfirm(false);
      queryClient.invalidateQueries({ queryKey: ['offering', offering.id] });
      queryClient.invalidateQueries({ queryKey: ['offerings'] });
      queryClient.invalidateQueries({ queryKey: ['offering-exams', offering.id] });
      queryClient.invalidateQueries({ queryKey: ['exam-outcomes'] });
    },
    onError: (err) => {
      setConfirm(false);
      setError(extractErrorMessage(err, 'Yeni sürüme geçilemedi.'));
    },
  });

  if (!visible || !upgrade) return null;

  const fromSet = upgrade.from === null ? null : sets.find((s) => s.versionNo === upgrade.from);
  const toSet = sets.find((s) => s.versionNo === upgrade.to);
  const from = fromSet?.outcomes.map((o) => o.description) ?? [];
  const to = toSet?.outcomes.map((o) => o.description) ?? [];
  // A missing source version (when one is expected) would show every outcome as added, so treat it as missing too.
  const versionsMissing = !toSet || (upgrade.from !== null && !fromSet);
  const closeConfirm = () => {
    if (!upgradeMutation.isPending) setConfirm(false);
  };

  const renderDiff = () => {
    if (setsLoading) {
      return (
        <p role="status" className="text-gray-600">
          Yükleniyor…
        </p>
      );
    }
    if (setsError) {
      return (
        <div role="alert" className="flex items-center gap-2 text-red-700">
          <span>{extractErrorMessage(setsErrorValue, 'Çıktı sürümleri yüklenemedi.')}</span>
          <button type="button" className={secondaryButtonClass} onClick={() => refetchSets()}>
            Tekrar dene
          </button>
        </div>
      );
    }
    if (versionsMissing) return <p className="text-gray-600">Sürüm bilgisi bulunamadı</p>;
    return (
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
            <span aria-hidden="true">{row.status === 'added' ? '+ ' : row.status === 'removed' ? '− ' : ''}</span>
            {row.status !== 'kept' && <span className="sr-only">{row.status === 'added' ? 'Eklendi: ' : 'Kaldırıldı: '}</span>}
            <span>{row.text}</span>
          </li>
        ))}
      </ul>
    );
  };

  return (
    <div className="mb-5 rounded-xl border border-amber-200 bg-amber-50 px-4 py-3 text-xs text-amber-900 space-y-3">
      <Alert kind="error" message={error} onClose={() => setError(null)} />
      <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-2">
        <span className="flex items-center gap-1.5 font-semibold">
          <AlertTriangle className="w-4 h-4" aria-hidden="true" />
          Öğrenme çıktıları güncellendi ({upgrade.from ? `v${upgrade.from}` : 'sürüm yok'} → v{upgrade.to})
        </span>
        <div className="flex gap-2">
          <button
            type="button"
            className={secondaryButtonClass}
            aria-expanded={showDiff}
            aria-controls={diffId}
            onClick={() => setShowDiff((v) => !v)}
          >
            {showDiff ? 'Farkı gizle' : 'Farkı gör'}
          </button>
          <button type="button" className={primaryButtonClass} onClick={() => setConfirm(true)}>
            Yeni sürüme geç
          </button>
        </div>
      </div>
      {showDiff && <div id={diffId}>{renderDiff()}</div>}
      {confirm && (
        <Modal title="Yeni çıktı sürümüne geç" onClose={closeConfirm}>
          <p className="text-xs text-gray-700">
            Bu ders açılışı v{upgrade.to} sürümüne geçecek. Açılıştaki sınavların soru–çıktı eşlemeleri silinir ve 5. adımda
            yeniden yapılması gerekir. Eski eşlemeler denetim kaydında saklanır.
          </p>
          <div className="flex justify-end gap-2 pt-4">
            <button
              type="button"
              className={secondaryButtonClass}
              disabled={upgradeMutation.isPending}
              onClick={closeConfirm}
            >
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
