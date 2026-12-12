import React, { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Pencil, Plus, Save, Trash2, X } from 'lucide-react';
import { extractErrorMessage } from '../../api/client';
import {
  assessmentApi,
  COMPONENT_TYPE_LABELS,
  GROUPABLE_TYPES,
  groupWeightTotal,
  isTopLevel,
  MAX_BONUS_POINTS,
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
    parentIndex:
      c.parentComponentId === null || c.parentComponentId === undefined
        ? null
        : ordered.findIndex((o) => o.id === c.parentComponentId),
    groupWeight: c.groupWeight ?? 0,
  }));
}

interface Props {
  offeringId: number;
  canEdit: boolean;
}

/**
 * Değerlendirme planı (yönerge §3, hoca geri bildirimi madde 7): Vize/Final grupları, grup içi ağırlıklar
 * (ör. Vize grubu: sınav %70 + proje %20 + quiz %10 → dönem notuna %40), bütünleme ve ayrı, sınırlı bonus.
 */
export const AssessmentPlanEditor: React.FC<Props> = ({ offeringId, canEdit }) => {
  const queryClient = useQueryClient();
  const { data: plan, isLoading, error } = useQuery({
    queryKey: ['assessment-plan', offeringId],
    queryFn: () => assessmentApi.getPlan(offeringId),
  });
  const [draft, setDraft] = useState<SaveAssessmentComponent[] | null>(null);
  const [serverError, setServerError] = useState<string | null>(null);
  const [bonusDraft, setBonusDraft] = useState<number | null>(null);

  useEffect(() => {
    setDraft(null);
    setBonusDraft(null);
  }, [offeringId]);

  const save = useMutation({
    mutationFn: (args: { components: SaveAssessmentComponent[]; bonusMaxPoints: number }) =>
      assessmentApi.savePlan(offeringId, args.components, args.bonusMaxPoints),
    onMutate: () => setServerError(null),
    onSuccess: () => {
      setDraft(null);
      setBonusDraft(null);
      queryClient.invalidateQueries({ queryKey: ['assessment-plan', offeringId] });
      queryClient.invalidateQueries({ queryKey: ['plan-term-evaluation', offeringId] });
    },
    onError: (err) => setServerError(extractErrorMessage(err, 'Plan kaydedilemedi.')),
  });

  if (isLoading) return <p className="text-xs text-gray-500">Değerlendirme planı yükleniyor…</p>;
  if (error || !plan) return <p role="alert" className="text-xs text-red-600">{extractErrorMessage(error, 'Plan yüklenemedi.')}</p>;

  const editing = draft !== null;
  const rows = draft ?? toDraft(plan.components);
  const bonusMax = bonusDraft ?? plan.bonusMaxPoints ?? 5;
  const errors = editing ? validatePlan(rows, bonusMax) : [];
  const total = planWeightTotal(rows);
  const finalIndexes = rows.map((r, i) => (r.type === 'Final' ? i : -1)).filter((i) => i >= 0);
  const groupHeads = rows.map((r, i) => (r.type === 'Midterm' || r.type === 'Final' ? i : -1)).filter((i) => i >= 0);
  const hasBonus = rows.some((r) => r.type === 'Bonus');
  const isHead = (i: number) => rows.some((r) => (r.parentIndex ?? null) === i);
  const shiftIndex = (value: number | null | undefined, removed: number) =>
    value === null || value === undefined || value === removed ? null : value > removed ? value - 1 : value;

  const update = (index: number, patch: Partial<SaveAssessmentComponent>) =>
    setDraft(rows.map((r, i) => (i === index ? { ...r, ...patch } : r)));

  const remove = (index: number) =>
    setDraft(
      rows
        .filter((_, i) => i !== index)
        .map((r) => ({
          ...r,
          replacesIndex: shiftIndex(r.replacesIndex, index),
          parentIndex: shiftIndex(r.parentIndex, index),
        })),
    );

  const scored = new Set(plan.components.filter((c) => c.hasScores).map((c) => c.id));

  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div>
          <h2 className="text-sm font-bold text-gray-900">Değerlendirme Planı</h2>
          <p className="text-[11px] text-gray-500">
            Dönem sonu ağırlıklarının toplamı %100 olmalıdır. Proje, ödev, uygulama ve kısa sınav bir sınav grubuna (Vize/Final)
            bağlanırsa önce grup puanı grup içi ağırlıklarla hesaplanır, sonra grubun dönem ağırlığıyla yansır; böylece temel
            vize/final dağılımı değişmez. Bütünleme finalin yerine geçer ve lehine olan not alınır. Bonus ayrı bir ek puandır,
            plandaki üst sınırı ve 100'ü aşamaz.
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
              <th className="px-3 py-2">Grup</th>
              <th className="px-3 py-2">Dönem ağırlığı (%)</th>
              <th className="px-3 py-2">Grup içi (%)</th>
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
                          parentIndex: GROUPABLE_TYPES.includes(type) ? (r.parentIndex ?? null) : null,
                          weight: type === 'Makeup' || type === 'Bonus' ? 0 : r.weight,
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
                  {editing && GROUPABLE_TYPES.includes(r.type) ? (
                    <select
                      aria-label={`${r.name || i + 1} grubu`}
                      value={r.parentIndex ?? ''}
                      onChange={(e) => {
                        const v = e.target.value === '' ? null : Number(e.target.value);
                        update(i, { parentIndex: v, weight: v === null ? r.weight : 0 });
                      }}
                      className="px-2 py-1 rounded-lg border border-gray-200"
                    >
                      <option value="">Ayrı bileşen</option>
                      {groupHeads.map((h) => (
                        <option key={h} value={h}>
                          {rows[h].name || COMPONENT_TYPE_LABELS[rows[h].type]} grubu
                        </option>
                      ))}
                    </select>
                  ) : (r.parentIndex ?? null) !== null ? (
                    <span className="text-gray-700">{rows[r.parentIndex!]?.name} grubu</span>
                  ) : isHead(i) ? (
                    <span className="font-semibold text-gray-700">Grup başı</span>
                  ) : (
                    <span className="text-gray-400">—</span>
                  )}
                </td>
                <td className="px-3 py-2">
                  {r.replacesIndex !== null ? (
                    <span className="text-gray-500">{rows[r.replacesIndex]?.name ?? '—'} yerine geçer</span>
                  ) : r.type === 'Bonus' ? (
                    <span className="text-gray-500">Ek puan (en fazla {bonusMax})</span>
                  ) : (r.parentIndex ?? null) !== null ? (
                    <span className="text-gray-500">Grup üzerinden</span>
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
                <td className="px-3 py-2">
                  {(r.parentIndex ?? null) !== null || isHead(i) ? (
                    editing ? (
                      <input
                        aria-label={`${r.name || i + 1} grup içi ağırlığı`}
                        type="number"
                        min={1}
                        max={99}
                        value={r.groupWeight ?? 0}
                        onChange={(e) => update(i, { groupWeight: Number(e.target.value) })}
                        className="w-20 px-2 py-1 rounded-lg border border-gray-200"
                      />
                    ) : (
                      <span>%{r.groupWeight ?? 0}</span>
                    )
                  ) : (
                    <span className="text-gray-400">—</span>
                  )}
                  {isHead(i) && (
                    <span
                      className={`ml-2 text-[11px] font-semibold ${groupWeightTotal(rows, i) === 100 ? 'text-emerald-600' : 'text-red-600'}`}
                    >
                      (grup toplamı %{groupWeightTotal(rows, i)})
                    </span>
                  )}
                </td>
                <td className="px-3 py-2 text-gray-500">
                  {r.type === 'Midterm' || r.type === 'Final' || r.type === 'Makeup'
                    ? 'Sınav sihirbazı'
                    : r.type === 'Bonus'
                      ? 'Doğrudan giriş (puan)'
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
              <td className="px-3 py-2 font-semibold" colSpan={3}>
                Dönem sonu toplamı
              </td>
              <td className={`px-3 py-2 font-bold ${total === 100 ? 'text-emerald-600' : 'text-red-600'}`} colSpan={editing ? 4 : 3}>
                %{total}
              </td>
            </tr>
          </tfoot>
        </table>
      </div>

      <PlanSummary rows={rows} bonusMax={bonusMax} />

      {editing && (
        <div className="space-y-2">
          <label className="flex items-center gap-2 text-xs text-gray-700">
            Bonus üst sınırı (puan):
            <input
              aria-label="Bonus üst sınırı"
              type="number"
              min={0}
              max={MAX_BONUS_POINTS}
              step={0.5}
              value={bonusMax}
              onChange={(e) => setBonusDraft(Number(e.target.value))}
              className="w-20 px-2 py-1 rounded-lg border border-gray-200"
            />
            <span className="text-[11px] text-gray-500">
              {hasBonus ? 'Bonus, ağırlıklı dönem puanına eklenir; sonuç 100’ü geçemez.' : 'Bonus için “Bonus (ek puan)” türünde bir bileşen ekleyin.'}
            </span>
          </label>
          <button
            type="button"
            onClick={() =>
              setDraft([...rows, { id: null, name: '', type: 'Quiz', weight: 0, replacesIndex: null, parentIndex: null, groupWeight: 0 }])
            }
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
              onClick={() =>
                save.mutate({
                  components: rows.map((r) => ({
                    ...r,
                    name: r.name.trim(),
                    groupWeight: (r.parentIndex ?? null) !== null || rows.some((x) => (x.parentIndex ?? null) === rows.indexOf(r)) ? r.groupWeight ?? 0 : 0,
                  })),
                  bonusMaxPoints: bonusMax,
                })
              }
              className="px-4 py-2 rounded-xl bg-[#F5C518] text-gray-900 text-xs font-bold disabled:opacity-50 flex items-center gap-1.5"
            >
              <Save className="w-3.5 h-3.5" aria-hidden="true" /> {save.isPending ? 'Kaydediliyor…' : 'Planı kaydet'}
            </button>
            <button
              type="button"
              onClick={() => {
                setDraft(null);
                setBonusDraft(null);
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

/** Planın okunabilir özeti: öğretim elemanı hangi bileşenin hangi gruba ve ne oranda katkı yaptığını görür. */
const PlanSummary: React.FC<{ rows: SaveAssessmentComponent[]; bonusMax: number }> = ({ rows, bonusMax }) => {
  const lines: string[] = [];
  rows.forEach((head, i) => {
    if (!isTopLevel(head)) return;
    const members = rows.filter((r) => (r.parentIndex ?? null) === i);
    const replacer = rows.find((r) => r.replacesIndex === i);
    const headText = replacer ? `${head.name} (lehine ise ${replacer.name})` : head.name;
    if (members.length === 0) {
      lines.push(`${headText} → dönem sonu notuna %${head.weight}`);
    } else {
      const parts = [`${headText} %${head.groupWeight ?? 0}`, ...members.map((m) => `${m.name} %${m.groupWeight ?? 0}`)];
      lines.push(`${head.name} grubu = ${parts.join(' + ')} → dönem sonu notuna %${head.weight}`);
    }
  });
  const bonus = rows.find((r) => r.type === 'Bonus');
  if (bonus) lines.push(`${bonus.name}: dönem puanına ayrıca eklenir (en fazla ${bonusMax} puan, sonuç en fazla 100)`);
  if (lines.length === 0) return null;
  return (
    <div className="rounded-xl bg-amber-50 border border-amber-100 px-3 py-2 text-[11px] text-gray-700" aria-label="Hesaplama özeti">
      <p className="font-semibold text-gray-900 mb-0.5">Hesaplama özeti</p>
      <ul className="list-disc pl-4 space-y-0.5">
        {lines.map((l) => (
          <li key={l}>{l}</li>
        ))}
      </ul>
    </div>
  );
};
