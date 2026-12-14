import React, { useState } from 'react';
import { Link } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  CalendarRange,
  Building2,
  ShieldCheck,
  FileText,
  ScanLine,
  Plus,
  ArrowRight,
  Pencil,
  UserCog,
  KeyRound,
} from 'lucide-react';
import { SubmittedReportsSection } from '../components/SubmittedReportsSection';
import { InstitutionalAccountsSection } from '../components/faculty/InstitutionalAccountsSection';
import { InstitutionalPasswordResetsSection } from '../components/faculty/InstitutionalPasswordResetsSection';
import { DepartmentReportPicker } from '../components/faculty/DepartmentReportPicker';
import { AppLayout } from '../components/AppLayout';
import { GradingRulesPanel } from '../components/GradingRulesPanel';
import { OpticalFormSettingsPanel } from '../components/OpticalFormSettingsPanel';
import {
  Alert,
  Card,
  Field,
  Modal,
  PanelShell,
  SectionHeader,
  dangerButtonClass,
  inputClass,
  primaryButtonClass,
  secondaryButtonClass,
  tdClass,
  thClass,
  type PanelTab,
} from '../components/PanelShell';
import {
  departmentsApi,
  extractErrorMessage,
  roleAssignmentsApi,
  termsApi,
  usersApi,
} from '../api/client';
import { useAuth } from '../context/AuthContext';
import { TERM_SEASON_LABELS, TERM_STATUS_LABELS, nextTermStatus } from '../lib/access';
import { DEFAULT_BOLOGNA_BASE_URL, bolognaProgramIdFromInput } from '../lib/bologna';
import type { DepartmentDto, OrgRole, TermDto, TermSeason } from '../types';

type FacultyTab =
  | 'terms'
  | 'departments'
  | 'roles'
  | 'accounts'
  | 'password-resets'
  | 'grading'
  | 'optical'
  | 'reports';

const TABS: PanelTab<FacultyTab>[] = [
  {
    key: 'terms',
    label: 'Dönemler',
    icon: <CalendarRange className="w-4 h-4" />,
    help: 'Yeni dönem açın ve tarihlerini girin. Dönem yalnızca ileri gider: Taslak → Aktif → Kapalı → Arşiv; kapanan dönemde veri değişmez. Fakülte raporu bu ekrandadır.',
  },
  {
    key: 'departments',
    label: 'Bölümler',
    icon: <Building2 className="w-4 h-4" />,
    help: 'Bölüm ekleyin veya düzenleyin. Bologna program kimliği yerine bölümün Bologna ders sayfası adresini de yapıştırabilirsiniz.',
  },
  {
    key: 'roles',
    label: 'Kurumsal Roller',
    icon: <ShieldCheck className="w-4 h-4" />,
    help: 'Personeli seçip Bölüm Başkanı veya Dekanlık rolünü verin. Her bölümde tek aktif başkan olur; başkanı değiştirmek için önce eskisinin rolünü kaldırın.',
  },
  {
    key: 'accounts',
    label: 'Kurumsal Hesaplar',
    icon: <UserCog className="w-4 h-4" />,
    help: 'Başkan adayına hesap açın; Dekanlık, başkan, aday ve kadro bölümü olmayan hesapları düzenleyin, geçici şifre verin veya pasifleştirin.',
  },
  {
    key: 'password-resets',
    label: 'Şifre Talepleri',
    icon: <KeyRound className="w-4 h-4" />,
    help: 'Başkanların, Dekanlık hesaplarının ve adayların şifre taleplerini onaylayın; geçici şifre bir kez gösterilir, kişiye iletin.',
  },
  {
    key: 'grading',
    label: 'Not Politikası',
    icon: <FileText className="w-4 h-4" />,
    help: 'Harf aralıklarını ve başarı eşiklerini düzenleyip yürürlük dönemini seçin. Kapanmış dönemlerin sonuçları değişmez.',
  },
  {
    key: 'optical',
    label: 'Optik Form Şablonu',
    icon: <ScanLine className="w-4 h-4" />,
    help: 'Optik okuyucu çıktısındaki alanların karakter konumlarını önizlemeye bakarak ayarlayın.',
  },
  {
    key: 'reports',
    label: 'Gönderilen Raporlar',
    icon: <FileText className="w-4 h-4" />,
    help: 'Bölümlerin gönderdiği raporları açıp inceleyin, gerekirse revizyon isteyin. Bölüm raporu için bölüm ve dönem seçin.',
  },
];

export const FacultyPanelPage: React.FC = () => {
  const [activeTab, setActiveTab] = useState<FacultyTab>('terms');

  return (
    <AppLayout
      breadcrumbs={[{ label: 'Sınav Değerlendirme Sistemi', to: '/dashboard' }, { label: 'Dekanlık Paneli' }]}
    >
      <PanelShell
        title="Dekanlık Paneli"
        help="Fakülte düzeyindeki ayarlar ve yönetim: dönemler, bölümler, roller, kurumsal hesaplar, not politikası ve gönderilen raporlar. Soldaki sekmelerden birini seçin."
        description="Dönemler, bölümler, kurumsal roller ve hesaplar, fakülte ayarları."
        tabs={TABS}
        activeTab={activeTab}
        onTabChange={setActiveTab}
      >
        {activeTab === 'terms' && <TermsSection />}
        {activeTab === 'departments' && <DepartmentsSection />}
        {activeTab === 'roles' && <RolesSection />}
        {activeTab === 'accounts' && <InstitutionalAccountsSection />}
        {activeTab === 'password-resets' && <InstitutionalPasswordResetsSection />}
        {activeTab === 'grading' && <GradingRulesPanel />}
        {activeTab === 'optical' && <OpticalFormSettingsPanel />}
        {activeTab === 'reports' && (
          <>
            <DepartmentReportPicker />
            <SubmittedReportsSection />
          </>
        )}
      </PanelShell>
    </AppLayout>
  );
};

// ==================== DÖNEMLER ====================

const TermsSection: React.FC = () => {
  const queryClient = useQueryClient();
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);
  const [form, setForm] = useState({ academicYear: '', season: 'Fall' as TermSeason, startDate: '', endDate: '' });

  const { data: terms = [], isLoading } = useQuery({ queryKey: ['terms'], queryFn: () => termsApi.list() });

  const refresh = () => {
    queryClient.invalidateQueries({ queryKey: ['terms'] });
    queryClient.invalidateQueries({ queryKey: ['offerings'] });
    queryClient.invalidateQueries({ queryKey: ['offering'] });
  };

  const createMutation = useMutation({
    mutationFn: () => termsApi.create(form),
    onSuccess: (term) => {
      setError(null);
      setSuccess(`${term.label} dönemi taslak olarak oluşturuldu.`);
      setForm({ academicYear: '', season: 'Fall', startDate: '', endDate: '' });
      refresh();
    },
    onError: (err) => setError(extractErrorMessage(err, 'Dönem oluşturulamadı.')),
  });

  const advanceMutation = useMutation({
    mutationFn: (term: TermDto) => termsApi.advance(term.id),
    onSuccess: (term) => {
      setError(null);
      setSuccess(`${term.label} dönemi "${TERM_STATUS_LABELS[term.status]}" durumuna alındı.`);
      refresh();
    },
    onError: (err) => setError(extractErrorMessage(err, 'Dönem durumu değiştirilemedi.')),
  });

  const handleAdvance = (term: TermDto) => {
    const next = nextTermStatus(term.status);
    if (!next) return;
    const warning =
      next === 'Archived'
        ? 'Arşivlenen dönem tamamen değişmez olur.'
        : next === 'Closed'
        ? 'Kapalı dönemde sınav işlemleri durur; yalnızca sorumlular gerekçeli not düzeltmesi yapabilir.'
        : 'Aktif dönemde sınav girişleri açılır.';
    if (
      window.confirm(
        `${term.label} dönemi "${TERM_STATUS_LABELS[term.status]}" → "${TERM_STATUS_LABELS[next]}" durumuna alınacak.\n${warning}\nBu işlem geri alınamaz. Devam edilsin mi?`
      )
    ) {
      advanceMutation.mutate(term);
    }
  };

  return (
    <div>
      <SectionHeader
        title="Dönemler"
        description="Dönem yaşam döngüsü yalnızca ileri yönde ilerler: Taslak → Aktif → Kapalı → Arşiv."
      />
      <Alert kind="error" message={error} onClose={() => setError(null)} />
      <Alert kind="success" message={success} onClose={() => setSuccess(null)} />

      <Card className="p-5 mb-5">
        <h3 className="text-sm font-bold text-gray-900 mb-4">Yeni Dönem</h3>
        <form
          className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-5 gap-3 items-end"
          onSubmit={(e) => {
            e.preventDefault();
            createMutation.mutate();
          }}
        >
          <Field label="Akademik Yıl" htmlFor="term-year">
            <input
              id="term-year"
              required
              pattern="\d{4}-\d{4}"
              placeholder="2027-2028"
              value={form.academicYear}
              onChange={(e) => setForm({ ...form, academicYear: e.target.value })}
              className={inputClass}
            />
          </Field>
          <Field label="Dönem" htmlFor="term-season">
            <select
              id="term-season"
              value={form.season}
              onChange={(e) => setForm({ ...form, season: e.target.value as TermSeason })}
              className={inputClass}
            >
              {(Object.keys(TERM_SEASON_LABELS) as TermSeason[]).map((s) => (
                <option key={s} value={s}>
                  {TERM_SEASON_LABELS[s]}
                </option>
              ))}
            </select>
          </Field>
          <Field label="Başlangıç" htmlFor="term-start">
            <input
              id="term-start"
              type="date"
              required
              value={form.startDate}
              onChange={(e) => setForm({ ...form, startDate: e.target.value })}
              className={inputClass}
            />
          </Field>
          <Field label="Bitiş" htmlFor="term-end">
            <input
              id="term-end"
              type="date"
              required
              value={form.endDate}
              onChange={(e) => setForm({ ...form, endDate: e.target.value })}
              className={inputClass}
            />
          </Field>
          <button type="submit" disabled={createMutation.isPending} className={primaryButtonClass}>
            <Plus className="w-4 h-4" />
            {createMutation.isPending ? 'Oluşturuluyor...' : 'Dönem Oluştur'}
          </button>
        </form>
      </Card>

      <Card className="overflow-x-auto">
        <table className="w-full">
          <thead className="bg-gray-50/80 border-b border-gray-100">
            <tr>
              <th className={thClass}>Dönem</th>
              <th className={thClass}>Tarihler</th>
              <th className={thClass}>Durum</th>
              <th className={thClass}>İşlem</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-gray-100">
            {isLoading && (
              <tr>
                <td className={tdClass} colSpan={4}>
                  Yükleniyor...
                </td>
              </tr>
            )}
            {terms.map((term) => {
              const next = nextTermStatus(term.status);
              return (
                <tr key={term.id}>
                  <td className={`${tdClass} font-semibold`}>{term.label}</td>
                  <td className={tdClass}>
                    {new Date(term.startDate).toLocaleDateString('tr-TR')} –{' '}
                    {new Date(term.endDate).toLocaleDateString('tr-TR')}
                  </td>
                  <td className={tdClass}>{TERM_STATUS_LABELS[term.status]}</td>
                  <td className={`${tdClass} flex flex-wrap items-center gap-2`}>
                    <Link to={`/reports/faculty/${term.id}`} className={secondaryButtonClass}>
                      <FileText className="w-3.5 h-3.5" aria-hidden="true" />
                      Fakülte raporu
                    </Link>
                    {next ? (
                      <button
                        type="button"
                        disabled={advanceMutation.isPending}
                        onClick={() => handleAdvance(term)}
                        className={secondaryButtonClass}
                      >
                        <ArrowRight className="w-3.5 h-3.5" />
                        {TERM_STATUS_LABELS[next]} yap
                      </button>
                    ) : (
                      <span className="text-gray-400">Değişmez</span>
                    )}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </Card>
    </div>
  );
};

// ==================== BÖLÜMLER ====================

/** Validation messages the backend returned for one field of a 400 ProblemDetails (case-insensitive key). */
function fieldErrors(err: unknown, field: string): string | null {
  const errors = (err as { response?: { data?: { errors?: Record<string, string[]> } } } | null)?.response?.data
    ?.errors;
  if (!errors) return null;
  const key = Object.keys(errors).find((k) => k.toLowerCase() === field.toLowerCase());
  return key && errors[key]?.length ? errors[key].join(' ') : null;
}

export const DepartmentsSection: React.FC = () => {
  const queryClient = useQueryClient();
  const [error, setError] = useState<string | null>(null);
  const [bolognaError, setBolognaError] = useState<string | null>(null);
  const [editing, setEditing] = useState<DepartmentDto | 'new' | null>(null);
  const [form, setForm] = useState({ code: '', name: '', isActive: true, bolognaProgramId: '' });

  const { data: departments = [], isLoading } = useQuery({
    queryKey: ['departments'],
    queryFn: () => departmentsApi.list(),
  });
  const { data: bolognaSource } = useQuery({
    queryKey: ['bologna-source'],
    queryFn: () => departmentsApi.bolognaSource(),
    staleTime: 5 * 60_000,
  });
  const bolognaBaseUrl = bolognaSource?.baseUrl ?? DEFAULT_BOLOGNA_BASE_URL;
  const bolognaHost = bolognaBaseUrl.replace(/^[a-z]+:\/\//i, '');

  const saveMutation = useMutation({
    mutationFn: () => {
      const payload = { ...form, bolognaProgramId: form.bolognaProgramId.trim() || null };
      return editing && editing !== 'new'
        ? departmentsApi.update(editing.id, payload)
        : departmentsApi.create(payload);
    },
    onSuccess: () => {
      setError(null);
      setBolognaError(null);
      setEditing(null);
      queryClient.invalidateQueries({ queryKey: ['departments'] });
    },
    onError: (err) => {
      const bolognaMessage = fieldErrors(err, 'bolognaProgramId');
      // Shown under the field instead of duplicating it in the top alert.
      setError(bolognaMessage ? null : extractErrorMessage(err, 'Bölüm kaydedilemedi.'));
      setBolognaError(bolognaMessage);
    },
  });

  const openEditor = (dept: DepartmentDto | 'new') => {
    setError(null);
    setBolognaError(null);
    setForm(
      dept === 'new'
        ? { code: '', name: '', isActive: true, bolognaProgramId: '' }
        : { code: dept.code, name: dept.name, isActive: dept.isActive, bolognaProgramId: dept.bolognaProgramId ?? '' }
    );
    setEditing(dept);
  };

  return (
    <div>
      <SectionHeader
        title="Bölümler"
        description="Bölüm başkanları Kurumsal Roller sekmesinden atanır."
        actions={
          <button type="button" onClick={() => openEditor('new')} className={primaryButtonClass}>
            <Plus className="w-4 h-4" />
            Yeni Bölüm
          </button>
        }
      />
      {!editing && <Alert kind="error" message={error} onClose={() => setError(null)} />}

      <Card className="overflow-x-auto">
        <table className="w-full">
          <thead className="bg-gray-50/80 border-b border-gray-100">
            <tr>
              <th className={thClass}>Kod</th>
              <th className={thClass}>Bölüm</th>
              <th className={thClass}>Başkan</th>
              <th className={thClass}>Durum</th>
              <th className={thClass}>Bologna</th>
              <th className={thClass} />
            </tr>
          </thead>
          <tbody className="divide-y divide-gray-100">
            {isLoading && (
              <tr>
                <td className={tdClass} colSpan={6}>
                  Yükleniyor...
                </td>
              </tr>
            )}
            {departments.map((d) => (
              <tr key={d.id}>
                <td className={`${tdClass} font-semibold`}>{d.code}</td>
                <td className={tdClass}>{d.name}</td>
                <td className={tdClass}>{d.headFullName ?? <span className="text-gray-400">Atanmamış</span>}</td>
                <td className={tdClass}>{d.isActive ? 'Aktif' : 'Pasif'}</td>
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
                <td className={tdClass}>
                  <button type="button" onClick={() => openEditor(d)} className={secondaryButtonClass}>
                    <Pencil className="w-3.5 h-3.5" />
                    Düzenle
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </Card>

      {editing && (
        <Modal title={editing === 'new' ? 'Yeni Bölüm' : 'Bölümü Düzenle'} onClose={() => setEditing(null)}>
          <Alert kind="error" message={error} />
          <form
            className="space-y-4"
            onSubmit={(e) => {
              e.preventDefault();
              saveMutation.mutate();
            }}
          >
            <Field label="Bölüm Kodu" htmlFor="dept-code">
              <input
                id="dept-code"
                required
                maxLength={20}
                pattern="[A-Za-z0-9]+"
                value={form.code}
                onChange={(e) => setForm({ ...form, code: e.target.value.toUpperCase() })}
                className={inputClass}
              />
            </Field>
            <Field label="Bölüm Adı" htmlFor="dept-name">
              <input
                id="dept-name"
                required
                maxLength={150}
                value={form.name}
                onChange={(e) => setForm({ ...form, name: e.target.value })}
                className={inputClass}
              />
            </Field>
            <Field label="Bologna program kimliği" htmlFor="dept-bologna">
              <input
                id="dept-bologna"
                maxLength={200}
                pattern="[a-z0-9_\-]+"
                placeholder="teknoloji_fakultesi-bilgisayar_muhendisligi"
                value={form.bolognaProgramId}
                onChange={(e) => {
                  setBolognaError(null);
                  setForm({ ...form, bolognaProgramId: bolognaProgramIdFromInput(e.target.value, bolognaBaseUrl) });
                }}
                onBlur={() => setForm((f) => ({ ...f, bolognaProgramId: f.bolognaProgramId.trim() }))}
                title="Yalnızca küçük harf (a-z), rakam, alt çizgi (_) ve tire (-)"
                aria-invalid={bolognaError ? true : undefined}
                aria-describedby={bolognaError ? 'dept-bologna-help dept-bologna-error' : 'dept-bologna-help'}
                className={inputClass}
              />
              <p id="dept-bologna-help" className="mt-1 text-[11px] text-gray-500">
                {bolognaHost}/<strong>kimlik</strong>/dersler adresindeki program kısmı; ders sayfasının adresini
                yapıştırabilirsiniz. Boş bırakılabilir.
              </p>
              {bolognaError && (
                <p id="dept-bologna-error" role="alert" className="mt-1 text-[11px] font-semibold text-red-600">
                  {bolognaError}
                </p>
              )}
            </Field>
            <label className="flex items-center gap-2 text-xs font-semibold text-gray-800">
              <input
                type="checkbox"
                checked={form.isActive}
                onChange={(e) => setForm({ ...form, isActive: e.target.checked })}
              />
              Aktif
            </label>
            <div className="flex justify-end gap-2 pt-2">
              <button type="button" onClick={() => setEditing(null)} className={secondaryButtonClass}>
                İptal
              </button>
              <button type="submit" disabled={saveMutation.isPending} className={primaryButtonClass}>
                {saveMutation.isPending ? 'Kaydediliyor...' : 'Kaydet'}
              </button>
            </div>
          </form>
        </Modal>
      )}
    </div>
  );
};

// ==================== KURUMSAL ROLLER ====================

const ROLE_LABELS: Record<OrgRole, string> = {
  FacultyManagement: 'Dekanlık',
  DepartmentHead: 'Bölüm Başkanı',
};

const RolesSection: React.FC = () => {
  const queryClient = useQueryClient();
  const { user, refreshProfile } = useAuth();
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);
  const [includeRevoked, setIncludeRevoked] = useState(false);
  const [form, setForm] = useState<{ userId: number | ''; role: OrgRole; departmentId: number | '' }>({
    userId: '',
    role: 'DepartmentHead',
    departmentId: '',
  });

  const { data: assignments = [], isLoading } = useQuery({
    queryKey: ['role-assignments', includeRevoked],
    queryFn: () => roleAssignmentsApi.list(includeRevoked),
  });
  const { data: directory = [] } = useQuery({ queryKey: ['user-directory'], queryFn: () => usersApi.directory() });
  const { data: departments = [] } = useQuery({ queryKey: ['departments'], queryFn: () => departmentsApi.list() });

  const afterChange = async (affectedUserId: number) => {
    setError(null);
    await queryClient.invalidateQueries({ queryKey: ['role-assignments'] });
    await queryClient.invalidateQueries({ queryKey: ['departments'] });
    if (affectedUserId === user?.id) await refreshProfile();
  };

  const assignMutation = useMutation({
    mutationFn: () =>
      roleAssignmentsApi.assign({
        userId: Number(form.userId),
        role: form.role,
        departmentId: form.role === 'DepartmentHead' ? Number(form.departmentId) : null,
      }),
    onSuccess: async (a) => {
      setSuccess(`${a.userFullName} için ${ROLE_LABELS[a.role]} rolü verildi. Kullanıcının yeniden giriş yapması gerekir.`);
      setForm({ userId: '', role: form.role, departmentId: '' });
      await afterChange(a.userId);
    },
    onError: (err) => setError(extractErrorMessage(err, 'Rol atanamadı.')),
  });

  const revokeMutation = useMutation({
    mutationFn: (id: number) => roleAssignmentsApi.revoke(id),
    onSuccess: async (a) => {
      setSuccess(`${a.userFullName} kullanıcısının ${ROLE_LABELS[a.role]} rolü kaldırıldı.`);
      await afterChange(a.userId);
    },
    onError: (err) => setError(extractErrorMessage(err, 'Rol kaldırılamadı.')),
  });

  return (
    <div>
      <SectionHeader
        title="Kurumsal Roller"
        description="Dekanlık ve bölüm başkanı rolleri. Her bölümde aynı anda tek aktif başkan bulunur; kendi rolünüzü kaldıramazsınız."
      />
      <Alert kind="error" message={error} onClose={() => setError(null)} />
      <Alert kind="success" message={success} onClose={() => setSuccess(null)} />

      <Card className="p-5 mb-5">
        <h3 className="text-sm font-bold text-gray-900 mb-4">Rol Ata</h3>
        <form
          className="grid grid-cols-1 md:grid-cols-4 gap-3 items-end"
          onSubmit={(e) => {
            e.preventDefault();
            assignMutation.mutate();
          }}
        >
          <Field label="Personel" htmlFor="role-user">
            <select
              id="role-user"
              required
              value={form.userId}
              onChange={(e) => setForm({ ...form, userId: e.target.value === '' ? '' : Number(e.target.value) })}
              className={inputClass}
            >
              <option value="">Seçin</option>
              {directory.map((u) => (
                <option key={u.id} value={u.id}>
                  {u.fullName} ({u.email})
                </option>
              ))}
            </select>
          </Field>
          <Field label="Rol" htmlFor="role-type">
            <select
              id="role-type"
              value={form.role}
              onChange={(e) => setForm({ ...form, role: e.target.value as OrgRole, departmentId: '' })}
              className={inputClass}
            >
              <option value="DepartmentHead">Bölüm Başkanı</option>
              <option value="FacultyManagement">Dekanlık</option>
            </select>
          </Field>
          {form.role === 'DepartmentHead' ? (
            <Field label="Bölüm" htmlFor="role-dept">
              <select
                id="role-dept"
                required
                value={form.departmentId}
                onChange={(e) =>
                  setForm({ ...form, departmentId: e.target.value === '' ? '' : Number(e.target.value) })
                }
                className={inputClass}
              >
                <option value="">Seçin</option>
                {departments.map((d) => (
                  <option key={d.id} value={d.id}>
                    {d.name}
                    {d.headFullName ? ` (başkan: ${d.headFullName})` : ''}
                  </option>
                ))}
              </select>
            </Field>
          ) : (
            <div />
          )}
          <button type="submit" disabled={assignMutation.isPending} className={primaryButtonClass}>
            <Plus className="w-4 h-4" />
            Rolü Ver
          </button>
        </form>
      </Card>

      <label className="mb-3 flex items-center gap-2 text-xs text-gray-700">
        <input type="checkbox" checked={includeRevoked} onChange={(e) => setIncludeRevoked(e.target.checked)} />
        Kaldırılmış rolleri de göster
      </label>

      <Card className="overflow-x-auto">
        <table className="w-full">
          <thead className="bg-gray-50/80 border-b border-gray-100">
            <tr>
              <th className={thClass}>Personel</th>
              <th className={thClass}>Rol</th>
              <th className={thClass}>Bölüm</th>
              <th className={thClass}>Atanma</th>
              <th className={thClass} />
            </tr>
          </thead>
          <tbody className="divide-y divide-gray-100">
            {isLoading && (
              <tr>
                <td className={tdClass} colSpan={5}>
                  Yükleniyor...
                </td>
              </tr>
            )}
            {assignments.map((a) => (
              <tr key={a.id} className={a.revokedAt ? 'opacity-60' : ''}>
                <td className={`${tdClass} font-semibold`}>{a.userFullName}</td>
                <td className={tdClass}>{ROLE_LABELS[a.role]}</td>
                <td className={tdClass}>{a.departmentName ?? '—'}</td>
                <td className={tdClass}>
                  {new Date(a.assignedAt).toLocaleDateString('tr-TR')}
                  {a.revokedAt && ` · kaldırıldı ${new Date(a.revokedAt).toLocaleDateString('tr-TR')}`}
                </td>
                <td className={tdClass}>
                  {!a.revokedAt && a.userId !== user?.id && (
                    <button
                      type="button"
                      disabled={revokeMutation.isPending}
                      onClick={() => {
                        if (window.confirm(`${a.userFullName} kullanıcısının ${ROLE_LABELS[a.role]} rolü kaldırılsın mı?`)) {
                          revokeMutation.mutate(a.id);
                        }
                      }}
                      className={dangerButtonClass}
                    >
                      Rolü Kaldır
                    </button>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </Card>
    </div>
  );
};
