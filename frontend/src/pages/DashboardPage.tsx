import React, { useEffect, useMemo, useState } from 'react';
import { HelpTip } from '../components/HelpTip';
import { useNavigate } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { BookOpen, ChevronDown } from 'lucide-react';
import { AppLayout } from '../components/AppLayout';
import { offeringsApi, termsApi } from '../api/client';
import { useAuth } from '../context/AuthContext';
import { STAFF_ROLE_LABELS, TERM_STATUS_LABELS, pickDefaultTerm } from '../lib/access';
import type { OfferingDto, StaffRole, TermStatus } from '../types';

type ViewMode = 'mine' | 'scope';

const STATUS_BADGE: Record<TermStatus, string> = {
  Draft: 'bg-gray-50 text-gray-600 border-gray-200',
  Active: 'bg-emerald-50 text-emerald-700 border-emerald-200',
  Closed: 'bg-amber-50 text-amber-800 border-amber-200',
  Archived: 'bg-slate-100 text-slate-600 border-slate-200',
};

const ROLE_BADGE: Record<StaffRole, string> = {
  Responsible: 'bg-[#FFD600]/30 text-gray-900 border-[#E0B10F]/60',
  Assistant: 'bg-blue-50 text-blue-800 border-blue-200',
};

export const DashboardPage: React.FC = () => {
  const navigate = useNavigate();
  const { user, profile, hasManagementAccess } = useAuth();

  const [selectedTermId, setSelectedTermId] = useState<number | 'ALL' | null>(null);
  const [viewMode, setViewMode] = useState<ViewMode>('mine');

  const { data: terms = [] } = useQuery({
    queryKey: ['terms'],
    queryFn: () => termsApi.list(),
  });

  // Varsayılan dönem: aktif dönem, yoksa en yeni dönem.
  useEffect(() => {
    if (selectedTermId === null && terms.length > 0) {
      const initial = pickDefaultTerm(terms);
      if (initial) setSelectedTermId(initial.id);
    }
  }, [terms, selectedTermId]);

  const termFilter = typeof selectedTermId === 'number' ? selectedTermId : undefined;
  const effectiveMode: ViewMode = hasManagementAccess ? viewMode : 'mine';

  const { data: offerings = [], isLoading } = useQuery({
    queryKey: ['offerings', { termId: termFilter, mine: effectiveMode === 'mine' }, user?.id],
    queryFn: () => offeringsApi.list({ termId: termFilter, mine: effectiveMode === 'mine' }),
    enabled: selectedTermId !== null || terms.length === 0,
  });

  const myRoles = useMemo(() => {
    const map = new Map<number, StaffRole>();
    for (const o of profile?.offerings ?? []) map.set(o.offeringId, o.role);
    return map;
  }, [profile]);

  const responsibleNames = (offering: OfferingDto) =>
    offering.staff
      .filter((s) => s.role === 'Responsible')
      .map((s) => s.fullName)
      .join(', ');

  return (
    <AppLayout>
      <div className="flex flex-wrap items-center gap-x-6 gap-y-3 mb-7">
        <div className="flex items-center gap-3">
          <HelpTip text="Seçili dönemde size atanmış dersler listelenir; kart etiketi o dersteki rolünüzü (Sorumlu / Yardımcı) gösterir. Bir derse tıklayınca sınav kartları açılır." />
          <label htmlFor="term-select" className="text-sm font-semibold text-gray-700">
            Dönem:
          </label>
          <div className="relative">
            <select
              id="term-select"
              value={selectedTermId ?? ''}
              onChange={(e) =>
                setSelectedTermId(e.target.value === 'ALL' ? 'ALL' : Number(e.target.value))
              }
              className="appearance-none bg-white border border-gray-200/80 rounded-xl pl-4 pr-11 py-2.5 text-sm font-medium text-gray-800 shadow-2xs focus:outline-none focus:ring-2 focus:ring-[#F5C518] min-w-[240px] cursor-pointer"
            >
              {terms.map((t) => (
                <option key={t.id} value={t.id}>
                  {t.label} ({TERM_STATUS_LABELS[t.status]})
                </option>
              ))}
              <option value="ALL">Tüm Dönemler</option>
            </select>
            <ChevronDown className="w-4 h-4 text-gray-400 pointer-events-none absolute right-3.5 top-1/2 -translate-y-1/2" />
          </div>
        </div>

        {hasManagementAccess && (
          <div role="tablist" aria-label="Ders görünümü" className="flex rounded-xl border border-gray-200 bg-white p-1">
            {(
              [
                ['mine', 'Derslerim'],
                ['scope', 'Kapsamımdaki Dersler'],
              ] as const
            ).map(([mode, label]) => (
              <button
                key={mode}
                type="button"
                role="tab"
                aria-selected={viewMode === mode}
                onClick={() => setViewMode(mode)}
                className={`px-3.5 py-1.5 rounded-lg text-xs font-semibold transition ${
                  viewMode === mode ? 'bg-[#FFD600] text-gray-900' : 'text-gray-600 hover:bg-gray-50'
                }`}
              >
                {label}
              </button>
            ))}
          </div>
        )}
      </div>

      {isLoading ? (
        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-6">
          {[1, 2].map((i) => (
            <div key={i} className="h-44 bg-white rounded-2xl border border-gray-100 animate-pulse p-6" />
          ))}
        </div>
      ) : offerings.length === 0 ? (
        <div className="bg-white rounded-2xl border border-gray-100 shadow-sm p-10 text-center max-w-md">
          <div className="w-12 h-12 rounded-xl bg-[#FFD600] flex items-center justify-center mx-auto mb-3">
            <BookOpen className="w-6 h-6 text-gray-900" />
          </div>
          <h3 className="text-base font-bold text-gray-900">Bu dönemde ders bulunamadı</h3>
          <p className="mt-1 text-xs text-gray-500">
            {effectiveMode === 'mine'
              ? 'Bu dönemde size atanmış bir ders yok. Ders atamaları bölüm başkanı tarafından yapılır.'
              : 'Kapsamınızda bu döneme ait açılmış bir ders yok. Ders açılışları Bölüm Paneli üzerinden yapılır.'}
          </p>
        </div>
      ) : (
        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-6">
          {offerings.map((offering) => {
            const role = myRoles.get(offering.id);
            const responsibles = responsibleNames(offering);
            return (
              <button
                type="button"
                key={offering.id}
                onClick={() => navigate(`/offerings/${offering.id}`)}
                className="group text-left bg-white rounded-2xl border border-gray-100 shadow-xs hover:shadow-md transition-all p-6 cursor-pointer flex flex-col justify-between min-h-[168px]"
              >
                <div className="flex items-start justify-between gap-3">
                  <div className="flex items-center gap-3.5">
                    <div className="w-11 h-11 rounded-xl bg-[#FFD600] text-gray-900 flex items-center justify-center shrink-0 shadow-2xs">
                      <BookOpen className="w-5 h-5 stroke-[2]" />
                    </div>
                    <span className="text-[15px] font-medium text-gray-800 tracking-tight">
                      {offering.courseCode}
                    </span>
                  </div>
                  <div className="flex flex-col items-end gap-1">
                    {role ? (
                      <span className={`px-2 py-0.5 rounded-md border text-[11px] font-semibold ${ROLE_BADGE[role]}`}>
                        {STAFF_ROLE_LABELS[role]}
                      </span>
                    ) : (
                      <span className="px-2 py-0.5 rounded-md border text-[11px] font-medium bg-gray-50 text-gray-600 border-gray-200">
                        Salt okunur
                      </span>
                    )}
                    <span
                      className={`px-2 py-0.5 rounded-md border text-[11px] font-medium ${STATUS_BADGE[offering.termStatus]}`}
                    >
                      {TERM_STATUS_LABELS[offering.termStatus]}
                    </span>
                  </div>
                </div>

                <div className="mt-5 space-y-1.5">
                  <h2 className="text-[15px] font-medium text-gray-700 group-hover:text-gray-900 transition">
                    {offering.courseName}
                  </h2>
                  <p className="text-xs text-gray-500">
                    {offering.departmentName}
                    {selectedTermId === 'ALL' && ` · ${offering.academicYear}`}
                  </p>
                  {responsibles && <p className="text-xs text-gray-500">Sorumlu: {responsibles}</p>}
                </div>
              </button>
            );
          })}
        </div>
      )}
    </AppLayout>
  );
};
