// src/components/bologna/OutcomeSetHistory.tsx
import React, { useEffect, useRef, useState } from 'react';
import axios from 'axios';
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

/** A draft row; `key` is a client-only React key and is never sent to the API. */
interface DraftRow {
  key: number;
  code: string;
  description: string;
}

const isConflict = (err: unknown) => axios.isAxiosError(err) && err.response?.status === 409;

/** Version history of a catalog course and the "Elle yeni sürüm" editor (spec K4). */
export const OutcomeSetHistory: React.FC<Props> = ({ courseId, canEdit }) => {
  const queryClient = useQueryClient();
  const [draft, setDraft] = useState<DraftRow[] | null>(null);
  const [note, setNote] = useState('');
  const [error, setError] = useState<string | null>(null);
  const nextKey = useRef(0);
  const newRow = (code = '', description = ''): DraftRow => ({ key: nextKey.current++, code, description });

  // A draft belongs to one course: drop it when the component is reused for another course.
  useEffect(() => {
    setDraft(null);
    setNote('');
    setError(null);
  }, [courseId]);

  const { data, isLoading, isError } = useQuery({
    queryKey: ['outcome-sets', courseId],
    queryFn: () => catalogCoursesApi.listOutcomeSets(courseId),
  });
  const sets = data ?? [];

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
    onError: (err) => {
      setError(extractErrorMessage(err, 'Yeni sürüm kaydedilemedi.'));
      // A concurrent version was created: show the newest history so the user can redo the edit on top of it.
      if (isConflict(err)) {
        queryClient.invalidateQueries({ queryKey: ['outcome-sets', courseId] });
      }
    },
  });

  const startDraft = () => {
    const latest = sets[0];
    setDraft(latest ? latest.outcomes.map((o) => newRow(o.code, o.description)) : [newRow()]);
    setNote('');
    setError(null);
  };

  const canSave = !!draft && draft.length > 0 && draft.every((o) => o.description.trim()) && note.trim().length > 0;

  if (isLoading) return <div className="text-xs text-gray-500">Yükleniyor...</div>;
  const loadError = isError ? 'Öğrenme çıktısı sürümleri yüklenemedi.' : null;
  if (loadError && !data) return <Alert kind="error" message={loadError} />;

  return (
    <div className="space-y-4">
      <Alert kind="error" message={loadError} />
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

      {canEdit && draft && (
        <div className="rounded-xl border border-amber-200 bg-amber-50/40 p-3 space-y-3">
          <Alert kind="error" message={error} />
          {draft.map((o, idx) => (
            <div key={o.key} className="flex gap-2">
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
                title={draft.length === 1 ? 'Bir sürümde en az bir çıktı olmalı.' : undefined}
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
            onClick={() => setDraft([...draft, newRow()])}
          >
            <Plus className="w-3.5 h-3.5" />
            Çıktı ekle
          </button>
          <Field label="Sürüm notu (zorunlu)" htmlFor={`outcome-note-${courseId}`}>
            <input
              id={`outcome-note-${courseId}`}
              value={note}
              maxLength={500}
              required
              onChange={(e) => setNote(e.target.value)}
              className={inputClass}
            />
          </Field>
          <div className="flex justify-end gap-2">
            <button
              type="button"
              className={secondaryButtonClass}
              onClick={() => {
                setDraft(null);
                setError(null);
              }}
            >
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
