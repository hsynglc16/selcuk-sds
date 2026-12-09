import React, { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Pencil, Plus, Save, Trash2, X } from 'lucide-react';
import { extractErrorMessage } from '../../api/client';
import {
  assessmentApi,
  COMPONENT_TYPE_LABELS,
  planWeightTotal,
  validatePlan,
  type AssessmentComponentDto,
  type AssessmentComponentType,
  type SaveAssessmentComponent,
} from '../../api/assessment';

const TYPES = Object.keys(COMPONENT_TYPE_LABELS) as AssessmentComponentType[];

function toDraft(components: AssessmentComponentDto[]): SaveAssessmentComponent[] {
  const ordered = [...components].sort((a, b) => a.orderNo - b.orderNo);
  return ordered.map((c) => ({
    id: c.id,
    name: c.name,
    type: c.type,
    weight: c.weight,
    replacesIndex: c.replacesComponentId === null ? null : ordered.findIndex((o) => o.id === c.replacesComponentId),
  }));
}

interface Props {
  offeringId: number;
  canEdit: boolean;
}

/** Değerlendirme planı: bileşenler, ağırlıklar, bütünlemenin finalin yerine geçmesi (yönerge §3). */
export const AssessmentPlanEditor: React.FC<Props> = ({ offeringId, canEdit }) => {
  const queryClient = useQueryClient();
  const { data: plan, isLoading, error } = useQuery({
    queryKey: ['assessment-plan', offeringId],
    queryFn: () => assessmentApi.getPlan(offeringId),
  });
  const [draft, setDraft] = useState<SaveAssessmentComponent[] | null>(null);
  const [serverError, setServerError] = useState<string | null>(null);

  useEffect(() => {
    setDraft(null);
  }, [offeringId]);

  const save = useMutation({
    mutationFn: (components: SaveAssessmentComponent[]) => assessmentApi.savePlan(offeringId, components),
    onMutate: () => setServerError(null),
    onSuccess: () => {
      setDraft(null);
      queryClient.invalidateQueries({ queryKey: ['assessment-plan', offeringId] });
      queryClient.invalidateQueries({ queryKey: ['plan-term-evaluation', offeringId] });
    },
    onError: (err) => setServerError(extractErrorMessage(err, 'Plan kaydedilemedi.')),
  });

  if (isLoading) return <p className="text-xs text-gray-500">Değerlendirme planı yükleniyor…</p>;
  if (error || !plan) return <p role="alert" className="text-xs text-red-600">{extractErrorMessage(error, 'Plan yüklenemedi.')}</p>;

  const editing = draft !== null;
  const rows = draft ?? toDraft(plan.components);
  const errors = editing ? validatePlan(rows) : [];
  const total = planWeightTotal(rows);
  const finalIndexes = rows.map((r, i) => (r.type === 'Final' ? i : -1)).filter((i) => i >= 0);

  const update = (index: number, patch: Partial<SaveAssessmentComponent>) =>
    setDraft(rows.map((r, i) => (i === index ? { ...r, ...patch } : r)));

  const remove = (index: number) =>
    setDraft(
      rows
        .filter((_, i) => i !== index)
        .map((r) => ({
          ...r,
          replacesIndex:
            r.replacesIndex === null || r.replacesIndex === index
              ? null
              : r.replacesIndex > index
                ? r.replacesIndex - 1
                : r.replacesIndex,
        })),
    );

  const scored = new Set(plan.components.filter((c) => c.hasScores).map((c) => c.id));

  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h2 className="text-sm font-bold text-gray-900">Değerlendirme Planı</h2>
          <p className="text-[11px] text-gray-500">
            Bileşenlerin ağırlık toplamı %100 olmalıdır. Bütünleme finalin yerine geçer ve öğrencinin lehine olan not alınır.
          </p>
        </div>
        {canEdit && !editing && (
          <button
            type="button"
            onClick={() => setDraft(toDraft(plan.components))}
            className="px-3 py-1.5 rounded-xl border border-gray-200 text-xs font-semibold text-gray-700 hover:bg-gray-50 flex items-center gap-1.5"
          >
            <Pencil className="w-3.5 h-3.5" aria-hidden="true" /> Planı düzenle
          </button>
        )}
      </div>

      <div className="overflow-x-auto rounded-xl border border-gray-100">
        <table className="w-full text-left text-xs">
          <thead className="bg-gray-50 text-gray-600">
            <tr>
              <th className="px-3 py-2">Bileşen</th>
              <th className="px-3 py-2">Tür</th>
              <th className="px-3 py-2">Ağırlık (%)</th>
              <th className="px-3 py-2">Not</th>
              {editing && <th className="px-3 py-2"><span className="sr-only">İşlemler</span></th>}
            </tr>
          </thead>
          <tbody>
            {rows.map((r, i) => (
              <tr key={r.id ?? `new-${i}`} className="border-t border-gray-100">
                <td className="px-3 py-2">
                  {editing ? (
                    <input
                      aria-label={`${i + 1}. bileşen adı`}
                      value={r.name}
                      maxLength={60}
                      onChange={(e) => update(i, { name: e.target.value })}
                      className="w-40 px-2 py-1 rounded-lg border border-gray-200"
                    />
                  ) : (
                    <span className="font-semibold text-gray-900">{r.name}</span>
                  )}
                </td>
                <td className="px-3 py-2">
                  {editing ? (
                    <select
                      aria-label={`${i + 1}. bileşen türü`}
                      value={r.type}
                      disabled={r.id !== null && scored.has(r.id)}
                      onChange={(e) => {
                        const type = e.target.value as AssessmentComponentType;
                        update(i, {
                          type,
                          replacesIndex: type === 'Makeup' ? (finalIndexes[0] ?? null) : null,
                          weight: type === 'Makeup' ? 0 : r.weight,
                        });
                      }}
                      className="px-2 py-1 rounded-lg border border-gray-200"
                    >
                      {TYPES.map((t) => (
                        <option key={t} value={t}>
                          {COMPONENT_TYPE_LABELS[t]}
                        </option>
                      ))}
                    </select>
                  ) : (
                    COMPONENT_TYPE_LABELS[r.type]
                  )}
                </td>
                <td className="px-3 py-2">
                  {r.replacesIndex !== null ? (
                    <span className="text-gray-500">{rows[r.replacesIndex]?.name ?? '—'} yerine geçer</span>
                  ) : editing ? (
                    <input
                      aria-label={`${r.name || i + 1} ağırlığı`}
                      type="number"
                      min={0}
                      max={100}
                      value={r.weight}
                      onChange={(e) => update(i, { weight: Number(e.target.value) })}
                      className="w-20 px-2 py-1 rounded-lg border border-gray-200"
                    />
                  ) : (
                    <span className="font-semibold">%{r.weight}</span>
                  )}
                </td>
                <td className="px-3 py-2 text-gray-500">
                  {r.type === 'Midterm' || r.type === 'Final' || r.type === 'Makeup'
                    ? 'Sınav sihirbazı'
                    : 'Doğrudan not girişi'}
                </td>
                {editing && (
                  <td className="px-3 py-2 text-right">
                    <button
                      type="button"
                      onClick={() => remove(i)}
                      disabled={r.id !== null && scored.has(r.id)}
                      title={r.id !== null && scored.has(r.id) ? 'Notu girilmiş bileşen silinemez.' : undefined}
                      aria-label={`${r.name || i + 1} bileşenini kaldır`}
                      className="p-1.5 rounded-lg text-red-600 hover:bg-red-50 disabled:opacity-30"
                    >
                      <Trash2 className="w-3.5 h-3.5" aria-hidden="true" />
                    </button>
                  </td>
                )}
              </tr>
            ))}
          </tbody>
          <tfoot>
            <tr className="border-t border-gray-200 bg-gray-50">
              <td className="px-3 py-2 font-semibold" colSpan={2}>
                Toplam
              </td>
              <td className={`px-3 py-2 font-bold ${total === 100 ? 'text-emerald-600' : 'text-red-600'}`} colSpan={editing ? 3 : 2}>
                %{total}
              </td>
            </tr>
          </tfoot>
        </table>
      </div>

      {editing && (
        <div className="space-y-2">
          <button
            type="button"
            onClick={() => setDraft([...rows, { id: null, name: '', type: 'Quiz', weight: 0, replacesIndex: null }])}
            className="px-3 py-1.5 rounded-xl border border-dashed border-gray-300 text-xs font-semibold text-gray-700 hover:bg-gray-50 flex items-center gap-1.5"
          >
            <Plus className="w-3.5 h-3.5" aria-hidden="true" /> Bileşen ekle
          </button>
          {errors.length > 0 && (
            <ul role="alert" className="text-xs text-red-600 list-disc pl-5 space-y-0.5">
              {errors.map((e) => (
                <li key={e}>{e}</li>
              ))}
            </ul>
          )}
          {serverError && (
            <p role="alert" className="text-xs text-red-600">
              {serverError}
            </p>
          )}
          <div className="flex gap-2">
            <button
              type="button"
              disabled={errors.length > 0 || save.isPending}
              onClick={() => save.mutate(rows.map((r) => ({ ...r, name: r.name.trim() })))}
              className="px-4 py-2 rounded-xl bg-[#F5C518] text-gray-900 text-xs font-bold disabled:opacity-50 flex items-center gap-1.5"
            >
              <Save className="w-3.5 h-3.5" aria-hidden="true" /> {save.isPending ? 'Kaydediliyor…' : 'Planı kaydet'}
            </button>
            <button
              type="button"
              onClick={() => {
                setDraft(null);
                setServerError(null);
              }}
              className="px-4 py-2 rounded-xl border border-gray-200 text-xs font-semibold text-gray-700 flex items-center gap-1.5"
            >
              <X className="w-3.5 h-3.5" aria-hidden="true" /> Vazgeç
            </button>
          </div>
        </div>
      )}
    </div>
  );
};
