import React, { useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { UserPlus, UserMinus, Users, AlertCircle, Repeat } from 'lucide-react';
import { extractErrorMessage, offeringsApi, usersApi } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { STAFF_ROLE_LABELS, type OfferingCapabilities } from '../lib/access';
import type { OfferingDto, StaffMemberDto, StaffRole } from '../types';

interface OfferingTeamPanelProps {
  offering: OfferingDto;
  capabilities: OfferingCapabilities;
}

/** "Ders Ekibi": responsible / assistant list with add-remove controls allowed by the caller's role. */
export const OfferingTeamPanel: React.FC<OfferingTeamPanelProps> = ({ offering, capabilities }) => {
  const queryClient = useQueryClient();
  const { refreshProfile, user } = useAuth();
  const [error, setError] = useState<string | null>(null);

  const canManage: Record<StaffRole, boolean> = {
    Responsible: capabilities.canManageResponsibles,
    Assistant: capabilities.canManageAssistants,
  };
  const needsDirectory = canManage.Responsible || canManage.Assistant;

  const { data: directory = [] } = useQuery({
    queryKey: ['user-directory'],
    queryFn: () => usersApi.directory(),
    enabled: needsDirectory,
  });

  const onTeamChanged = async (updated: OfferingDto) => {
    setError(null);
    queryClient.setQueryData(['offering', offering.id], updated);
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['offerings'] }),
      refreshProfile(),
    ]);
  };

  const addMutation = useMutation({
    mutationFn: ({ role, userId }: { role: StaffRole; userId: number }) =>
      role === 'Responsible'
        ? offeringsApi.addResponsible(offering.id, userId)
        : offeringsApi.addAssistant(offering.id, userId),
    onSuccess: onTeamChanged,
    onError: (err) => setError(extractErrorMessage(err, 'Atama yapılamadı.')),
  });

  // Replace = add the new responsible first, then revoke the old one (the last responsible cannot be removed).
  const replaceMutation = useMutation({
    mutationFn: async ({ oldStaffId, userId }: { oldStaffId: number; userId: number }) => {
      await offeringsApi.addResponsible(offering.id, userId);
      return offeringsApi.removeResponsible(offering.id, oldStaffId);
    },
    onSuccess: onTeamChanged,
    onError: async (err) => {
      setError(extractErrorMessage(err, 'Sorumlu değiştirilemedi.'));
      await queryClient.invalidateQueries({ queryKey: ['offerings'] });
    },
  });

  const removeMutation = useMutation({
    mutationFn: (member: StaffMemberDto) =>
      member.role === 'Responsible'
        ? offeringsApi.removeResponsible(offering.id, member.id)
        : offeringsApi.removeAssistant(offering.id, member.id),
    onSuccess: onTeamChanged,
    onError: (err) => setError(extractErrorMessage(err, 'Yetki kaldırılamadı.')),
  });

  const sections: { role: StaffRole; title: string; empty: string }[] = [
    { role: 'Responsible', title: 'Sorumlu Öğretim Elemanları', empty: 'Henüz sorumlu atanmamış.' },
    { role: 'Assistant', title: 'Yardımcı Öğretim Elemanları', empty: 'Yardımcı öğretim elemanı yok.' },
  ];

  return (
    <div className="space-y-5">
      {error && (
        <div role="alert" className="flex items-start gap-2 rounded-xl bg-red-50 border border-red-200 p-3 text-xs text-red-700">
          <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
          <span>{error}</span>
        </div>
      )}

      {sections.map((section) => {
        const members = offering.staff.filter((s) => s.role === section.role);
        return (
          <section key={section.role} className="bg-white rounded-2xl border border-gray-100 shadow-2xs p-5">
            <div className="flex items-center gap-2 mb-4">
              <Users className="w-4 h-4 text-gray-500" />
              <h3 className="text-sm font-bold text-gray-900">{section.title}</h3>
            </div>

            {members.length === 0 ? (
              <p className="text-xs text-gray-500">{section.empty}</p>
            ) : (
              <ul className="divide-y divide-gray-100">
                {members.map((m) => (
                  <li key={m.id} className="py-2.5 flex items-center justify-between gap-3">
                    <div>
                      <div className="text-sm font-medium text-gray-900">
                        {m.title ? `${m.title} ` : ''}
                        {m.fullName}
                        {m.userId === user?.id && <span className="ml-1.5 text-[11px] text-gray-500">(siz)</span>}
                      </div>
                      <div className="text-xs text-gray-500">{m.email}</div>
                    </div>
                    {canManage[section.role] && (
                      <button
                        type="button"
                        disabled={removeMutation.isPending}
                        onClick={() => {
                          if (window.confirm(`${m.fullName} için ${STAFF_ROLE_LABELS[m.role].toLowerCase()} yetkisi kaldırılsın mı?`)) {
                            removeMutation.mutate(m);
                          }
                        }}
                        className="flex items-center gap-1.5 px-3 py-1.5 rounded-lg border border-red-200 text-xs font-semibold text-red-700 hover:bg-red-50 disabled:opacity-50"
                      >
                        <UserMinus className="w-3.5 h-3.5" />
                        Yetkiyi Kaldır
                      </button>
                    )}
                  </li>
                ))}
              </ul>
            )}

            {section.role === 'Responsible' && canManage.Responsible && members.length > 0 && (
              <ReplaceResponsibleForm
                responsibles={members}
                candidates={directory.filter((d) => !offering.staff.some((s) => s.userId === d.id))}
                pending={replaceMutation.isPending}
                onReplace={(oldStaffId, userId) => replaceMutation.mutate({ oldStaffId, userId })}
              />
            )}

            {canManage[section.role] && (
              <AddStaffForm
                role={section.role}
                candidates={directory.filter((d) => !offering.staff.some((s) => s.userId === d.id))}
                pending={addMutation.isPending}
                onAdd={(userId) => addMutation.mutate({ role: section.role, userId })}
              />
            )}
          </section>
        );
      })}

      {!needsDirectory && (
        <p className="text-xs text-gray-500">
          Ders ekibini bölüm başkanı düzenler; dersin sorumlusu da yardımcı öğretim elemanı atayabilir.
        </p>
      )}
    </div>
  );
};

const ReplaceResponsibleForm: React.FC<{
  responsibles: StaffMemberDto[];
  candidates: { id: number; fullName: string; title?: string | null }[];
  pending: boolean;
  onReplace: (oldStaffId: number, userId: number) => void;
}> = ({ responsibles, candidates, pending, onReplace }) => {
  const [oldStaffId, setOldStaffId] = useState<number | ''>('');
  const [userId, setUserId] = useState<number | ''>('');
  const effectiveOld: number | '' = oldStaffId === '' ? (responsibles.length > 0 ? responsibles[0].id : '') : oldStaffId;

  return (
    <form
      className="mt-4 flex flex-wrap items-end gap-2 rounded-xl bg-gray-50 p-3"
      onSubmit={(e) => {
        e.preventDefault();
        if (effectiveOld !== '' && userId !== '') {
          onReplace(effectiveOld, userId);
          setUserId('');
          setOldStaffId('');
        }
      }}
    >
      {responsibles.length > 1 && (
        <select
          aria-label="Değiştirilecek sorumlu"
          value={effectiveOld}
          onChange={(e) => setOldStaffId(Number(e.target.value))}
          className="rounded-lg border border-gray-200 px-3 py-2 text-xs"
        >
          {responsibles.map((r) => (
            <option key={r.id} value={r.id}>
              {r.fullName}
            </option>
          ))}
        </select>
      )}
      <div className="flex-1 min-w-[180px]">
        <label className="block text-[11px] font-semibold text-gray-700 mb-1" htmlFor="replace-responsible">
          Sorumluyu değiştir{responsibles.length === 1 ? ` (${responsibles[0].fullName} yerine)` : ''}
        </label>
        <select
          id="replace-responsible"
          value={userId}
          onChange={(e) => setUserId(e.target.value === '' ? '' : Number(e.target.value))}
          className="w-full rounded-lg border border-gray-200 px-3 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-[#F5C518]"
        >
          <option value="">Yeni sorumlu seçin</option>
          {candidates.map((c) => (
            <option key={c.id} value={c.id}>
              {c.title ? `${c.title} ` : ''}
              {c.fullName}
            </option>
          ))}
        </select>
      </div>
      <button
        type="submit"
        disabled={userId === '' || pending}
        className="flex items-center gap-1.5 px-3.5 py-2 rounded-lg border border-gray-300 bg-white text-xs font-semibold text-gray-900 hover:bg-gray-100 disabled:opacity-50"
      >
        <Repeat className="w-3.5 h-3.5" />
        Değiştir
      </button>
    </form>
  );
};

const AddStaffForm: React.FC<{
  role: StaffRole;
  candidates: { id: number; fullName: string; title?: string | null; homeDepartmentName?: string | null }[];
  pending: boolean;
  onAdd: (userId: number) => void;
}> = ({ role, candidates, pending, onAdd }) => {
  const [selected, setSelected] = useState<number | ''>('');
  const [filter, setFilter] = useState('');
  const visible = useMemo(() => {
    const q = filter.trim().toLocaleLowerCase('tr-TR');
    return q ? candidates.filter((c) => c.fullName.toLocaleLowerCase('tr-TR').includes(q)) : candidates;
  }, [candidates, filter]);
  const label = role === 'Responsible' ? 'Sorumlu ekle' : 'Yardımcı ekle';

  return (
    <form
      className="mt-4 flex flex-wrap items-end gap-2"
      onSubmit={(e) => {
        e.preventDefault();
        if (selected !== '') {
          onAdd(selected);
          setSelected('');
        }
      }}
    >
      <div className="flex-1 min-w-[180px]">
        <label className="block text-[11px] font-semibold text-gray-700 mb-1" htmlFor={`filter-${role}`}>
          {label}
        </label>
        <input
          id={`filter-${role}`}
          type="search"
          value={filter}
          onChange={(e) => setFilter(e.target.value)}
          placeholder="İsimle ara"
          className="w-full rounded-lg border border-gray-200 px-3 py-2 text-xs mb-1.5 focus:outline-none focus:ring-2 focus:ring-[#F5C518]"
        />
        <select
          aria-label={`${label} — öğretim elemanı`}
          value={selected}
          onChange={(e) => setSelected(e.target.value === '' ? '' : Number(e.target.value))}
          className="w-full rounded-lg border border-gray-200 px-3 py-2 text-xs focus:outline-none focus:ring-2 focus:ring-[#F5C518]"
        >
          <option value="">Öğretim elemanı seçin</option>
          {visible.map((c) => (
            <option key={c.id} value={c.id}>
              {c.title ? `${c.title} ` : ''}
              {c.fullName}
              {c.homeDepartmentName ? ` — ${c.homeDepartmentName}` : ''}
            </option>
          ))}
        </select>
      </div>
      <button
        type="submit"
        disabled={selected === '' || pending}
        className="flex items-center gap-1.5 px-3.5 py-2 rounded-lg bg-[#FFD600] hover:bg-[#E0B10F] text-xs font-semibold text-gray-900 disabled:opacity-50"
      >
        <UserPlus className="w-3.5 h-3.5" />
        {label}
      </button>
    </form>
  );
};
