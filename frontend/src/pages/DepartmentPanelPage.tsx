import React, { useEffect, useMemo, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Users,
  KeyRound,
  Library,
  CalendarPlus,
  Plus,
  Pencil,
  UserPlus,
  ChevronDown,
  ChevronUp,
  RefreshCw,
  CalendarCheck,
  FileText,
  Trash2,
  Mail,
} from 'lucide-react';
import { SubmittedReportsSection } from '../components/SubmittedReportsSection';
import { AppLayout } from '../components/AppLayout';
import { TemporaryPasswordModal, type TemporaryPasswordInfo } from '../components/TemporaryPasswordModal';
import { LoginCredentialsDialog } from '../components/LoginCredentialsDialog';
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
  bolognaImportsApi,
  catalogCoursesApi,
  departmentsApi,
  extractErrorMessage,
  getConflictBatchId,
  getErrorCode,
  offeringsApi,
  passwordResetsApi,
  termsApi,
  usersApi,
} from '../api/client';
import { useAuth } from '../context/AuthContext';
import { OutcomeSetHistory } from '../components/bologna/OutcomeSetHistory';
import { OfferingTeamPanel } from '../components/OfferingTeamPanel';
import { outcomeVersionLabel } from '../lib/bologna';
import { CourseTypeBadge } from '../components/bologna/CourseTypeBadge';
import { TERM_STATUS_LABELS, getOfferingCapabilities, pickDefaultTerm } from '../lib/access';
import type {
  CatalogCourseDto,
  DepartmentRefDto,
  OfferingDto,
  PasswordResetStatus,
  SaveCatalogCourseRequest,
  SaveUserRequest,
  UserDto,
} from '../types';

type DepartmentTab = 'users' | 'password-resets' | 'catalog' | 'offerings' | 'reports';

const TABS: PanelTab<DepartmentTab>[] = [
  {
    key: 'users',
    label: 'Kullanıcılar',
    icon: <Users className="w-4 h-4" />,
    help: 'Bölümünüzdeki öğretim elemanlarına hesap açın. Birden çok kişiyi seçip “Giriş bilgisi gönder” ile 48 saat geçerli, tek kullanımlık şifre gönderin: SMTP varsa e-postayla gider, yoksa CSV/PDF liste indirirsiniz. Başkan ve Dekanlık hesaplarını Dekanlık yönetir.',
  },
  {
    key: 'password-resets',
    label: 'Şifre Talepleri',
    icon: <KeyRound className="w-4 h-4" />,
    help: 'Bölümünüzdeki personelin “Şifremi Unuttum” taleplerini onaylayın veya reddedin; geçici şifreyi kişiye iletin.',
  },
  {
    key: 'catalog',
    label: 'Katalog Dersler',
    icon: <Library className="w-4 h-4" />,
    help: '“Bologna’dan güncelle” ile dersleri çekin, farkları inceleyip onaylayın. Elle ders ve öğrenme çıktısı sürümü de ekleyebilirsiniz.',
  },
  {
    key: 'offerings',
    label: 'Ders Açılışları',
    icon: <CalendarPlus className="w-4 h-4" />,
    help: '“Dönemi Bologna’dan Başlat” ile dönemin derslerini toplu açın ya da tek tek ders açın, sorumlu ve yardımcı atayın. Sınavı olmayan yanlış açılışı açık dönemde silebilirsiniz.',
  },
  {
    key: 'reports',
    label: 'Gönderilen Raporlar',
    icon: <FileText className="w-4 h-4" />,
    help: 'Öğretim elemanlarının gönderdiği raporları inceleyin; eksik varsa gerekçe yazarak revizyon isteyin.',
  },
];

/** Departments the caller heads. The panel is open only to department heads (never to Dekanlık). */
function useScopeDepartments(): DepartmentRefDto[] {
  const { profile } = useAuth();
  return profile?.headOfDepartments ?? [];
}

/** Term picker + link to the printable department report (PDF via print, Word, Excel). */
const DepartmentReportLink: React.FC<{ departmentId: number }> = ({ departmentId }) => {
  const { data: terms = [] } = useQuery({ queryKey: ['terms'], queryFn: () => termsApi.list() });
  const [termId, setTermId] = useState<number | ''>('');
  const selected = termId === '' ? pickDefaultTerm(terms)?.id : termId;
  if (terms.length === 0) return null;
  return (
    <div className="mb-5 flex flex-wrap items-center gap-3">
      <label htmlFor="dept-report-term" className="text-xs font-semibold text-gray-700">
        Bölüm raporu dönemi:
      </label>
      <select
        id="dept-report-term"
        value={selected ?? ''}
        onChange={(e) => setTermId(Number(e.target.value))}
        className="rounded-xl border border-gray-200 bg-white px-3.5 py-2 text-xs font-medium focus:outline-none focus:ring-2 focus:ring-[#F5C518]"
      >
        {terms.map((t) => (
          <option key={t.id} value={t.id}>
            {t.label}
          </option>
        ))}
      </select>
      {selected && (
        <Link to={`/reports/department/${departmentId}?termId=${selected}`} className={secondaryButtonClass}>
          <FileText className="w-3.5 h-3.5" aria-hidden="true" />
          Bölüm raporu (PDF / Word / Excel)
        </Link>
      )}
    </div>
  );
};

export const DepartmentPanelPage: React.FC = () => {
  const [activeTab, setActiveTab] = useState<DepartmentTab>('users');
  const departments = useScopeDepartments();
  const [departmentId, setDepartmentId] = useState<number | 'ALL'>('ALL');
  const [tempPassword, setTempPassword] = useState<TemporaryPasswordInfo | null>(null);

  useEffect(() => {
    if (departments.length === 1 && departmentId === 'ALL') setDepartmentId(departments[0].id);
  }, [departments, departmentId]);

  return (
    <AppLayout
      breadcrumbs={[{ label: 'Sınav Değerlendirme Sistemi', to: '/dashboard' }, { label: 'Bölüm Paneli' }]}
    >
      <PanelShell
        title="Bölüm Paneli"
        help="Bölümünüzün hesapları, şifre talepleri, ders kataloğu ve ders açılışları. Birden çok bölümün başkanıysanız üstteki listeden bölüm seçin."
        description="Bölüm hesapları, şifre talepleri, ders kataloğu ve ders açılışları."
        tabs={TABS}
        activeTab={activeTab}
        onTabChange={setActiveTab}
      >
        {departments.length > 1 && (
          <div className="mb-5 flex items-center gap-3">
            <label htmlFor="dept-scope" className="text-xs font-semibold text-gray-700">
              Bölüm:
            </label>
            <select
              id="dept-scope"
              value={departmentId}
              onChange={(e) => setDepartmentId(e.target.value === 'ALL' ? 'ALL' : Number(e.target.value))}
              className="rounded-xl border border-gray-200 bg-white px-3.5 py-2 text-xs font-medium focus:outline-none focus:ring-2 focus:ring-[#F5C518]"
            >
              <option value="ALL">Tüm bölümler</option>
              {departments.map((d) => (
                <option key={d.id} value={d.id}>
                  {d.name}
                </option>
              ))}
            </select>
          </div>
        )}

        {departmentId !== 'ALL' && <DepartmentReportLink departmentId={departmentId} />}

        {activeTab === 'users' && (
          <UsersSection departments={departments} departmentId={departmentId} onTemporaryPassword={setTempPassword} />
        )}
        {activeTab === 'password-resets' && (
          <PasswordResetsSection departmentId={departmentId} onTemporaryPassword={setTempPassword} />
        )}
        {activeTab === 'catalog' && <CatalogSection departments={departments} departmentId={departmentId} />}
        {activeTab === 'offerings' && <OfferingsSection departments={departments} departmentId={departmentId} />}
        {activeTab === 'reports' && (
          <SubmittedReportsSection
            departmentName={departmentId === 'ALL' ? null : departments.find((d) => d.id === departmentId)?.name ?? null}
          />
        )}
      </PanelShell>

      <TemporaryPasswordModal info={tempPassword} onClose={() => setTempPassword(null)} />
    </AppLayout>
  );
};

interface SectionProps {
  departmentId: number | 'ALL';
}

// ==================== KULLANICILAR ====================

const emptyUserForm = (departmentId: number | 'ALL'): SaveUserRequest => ({
  personnelId: '',
  fullName: '',
  title: '',
  email: '',
  homeDepartmentId: departmentId === 'ALL' ? 0 : departmentId,
});

const UsersSection: React.FC<
  SectionProps & { departments: DepartmentRefDto[]; onTemporaryPassword: (info: TemporaryPasswordInfo) => void }
> = ({ departments, departmentId, onTemporaryPassword }) => {
  const queryClient = useQueryClient();
  const { user: currentUser } = useAuth();
  const [error, setError] = useState<string | null>(null);
  const [search, setSearch] = useState('');
  const [syncMessage, setSyncMessage] = useState<string | null>(null);
  const [editing, setEditing] = useState<UserDto | 'new' | null>(null);
  const [form, setForm] = useState<SaveUserRequest>(emptyUserForm(departmentId));

  const { data: users = [], isLoading } = useQuery({ queryKey: ['users'], queryFn: () => usersApi.list() });

  const visible = useMemo(() => {
    const q = search.trim().toLocaleLowerCase('tr-TR');
    return users.filter(
      (u) =>
        (departmentId === 'ALL' || u.homeDepartmentId === departmentId) &&
        (!q ||
          u.fullName.toLocaleLowerCase('tr-TR').includes(q) ||
          u.email.toLowerCase().includes(q) ||
          u.personnelId.includes(q))
    );
  }, [users, departmentId, search]);

  // "Giriş bilgisi gönder": active staff only; institutional accounts belong to the Dekanlık, the head's own account is excluded.
  const [selected, setSelected] = useState<Set<number>>(new Set());
  const [sending, setSending] = useState(false);
  const canSelect = (u: UserDto) =>
    u.isActive && u.id !== currentUser?.id && !u.isFacultyManagement && !u.isHeadCandidate && u.headOfDepartmentIds.length === 0;
  const selectable = visible.filter(canSelect);
  const allVisibleSelected = selectable.length > 0 && selectable.every((u) => selected.has(u.id));
  const toggle = (id: number) =>
    setSelected((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  const selectedUsers = users.filter((u) => selected.has(u.id) && canSelect(u));

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ['users'] });
    queryClient.invalidateQueries({ queryKey: ['user-directory'] });
  };

  const saveMutation = useMutation({
    mutationFn: async () => {
      const payload = { ...form, title: form.title?.trim() || null };
      if (editing && editing !== 'new') {
        await usersApi.update(editing.id, payload);
        return null;
      }
      return usersApi.create(payload);
    },
    onSuccess: (created) => {
      setError(null);
      setEditing(null);
      invalidate();
      saveMutation.reset();
      if (created) {
        onTemporaryPassword({
          fullName: created.user.fullName,
          email: created.user.email,
          password: created.temporaryPassword,
          expiresAt: created.temporaryPasswordExpiresAt,
        });
      }
    },
    onError: (err) => setError(extractErrorMessage(err, 'Kullanıcı kaydedilemedi.')),
  });

  const syncMutation = useMutation({
    mutationFn: () => usersApi.syncDirectoryEmails(departmentId as number),
    onSuccess: (res) => {
      setError(null);
      invalidate();
      const parts = [`${res.updated} hesabın e-postası personel rehberindeki profilinden güncellendi`];
      if (res.alreadyCorrect > 0) parts.push(`${res.alreadyCorrect} hesap zaten doğru`);
      if (res.notFound.length > 0) parts.push(`rehberde bulunamayanlar: ${res.notFound.join(', ')}`);
      if (res.conflicts.length > 0) parts.push(`e-postası başka hesapta kayıtlı olanlar: ${res.conflicts.join(', ')}`);
      setSyncMessage(`${parts.join('; ')}.`);
    },
    onError: (err) => {
      setSyncMessage(null);
      setError(extractErrorMessage(err, 'Personel rehberine ulaşılamadı.'));
    },
  });

  const activeMutation = useMutation({
    mutationFn: (u: UserDto) => (u.isActive ? usersApi.deactivate(u.id) : usersApi.activate(u.id)),
    onSuccess: () => {
      setError(null);
      invalidate();
    },
    onError: (err) => setError(extractErrorMessage(err, 'Kullanıcı durumu değiştirilemedi.')),
  });

  const deleteMutation = useMutation({
    mutationFn: (u: UserDto) => usersApi.remove(u.id),
    onSuccess: () => {
      setError(null);
      invalidate();
    },
    onError: (err) => setError(extractErrorMessage(err, 'Kullanıcı silinemedi.')),
  });

  const resetMutation = useMutation({
    mutationFn: (u: UserDto) => usersApi.resetPassword(u.id),
    onSuccess: (res, u) => {
      setError(null);
      invalidate();
      resetMutation.reset();
      onTemporaryPassword({ fullName: u.fullName, email: u.email, password: res.temporaryPassword, expiresAt: res.expiresAt });
    },
    onError: (err) => setError(extractErrorMessage(err, 'Geçici şifre oluşturulamadı.')),
  });

  const openEditor = (u: UserDto | 'new') => {
    setError(null);
    setForm(
      u === 'new'
        ? emptyUserForm(departmentId)
        : {
            personnelId: u.personnelId,
            fullName: u.fullName,
            title: u.title ?? '',
            email: u.email,
            homeDepartmentId: u.homeDepartmentId ?? 0,
          }
    );
    setEditing(u);
  };

  return (
    <div>
      <SectionHeader
        title="Kullanıcılar"
        description="Yeni hesaplara 72 saat geçerli geçici şifre verilir. Personeli seçip “Giriş bilgisi gönder” ile toplu, 48 saat geçerli tek kullanımlık şifre gönderebilirsiniz."
        actions={
          <div className="flex flex-wrap gap-2">
            {departmentId !== 'ALL' && (
              <button
                type="button"
                onClick={() => syncMutation.mutate()}
                disabled={syncMutation.isPending}
                title="Bologna'dan açılan hesapların e-postalarını selcuk.edu.tr personel rehberindeki profillerinden alır."
                className={secondaryButtonClass}
              >
                <RefreshCw className={`w-4 h-4 ${syncMutation.isPending ? 'animate-spin' : ''}`} />
                {syncMutation.isPending ? 'Rehber okunuyor…' : 'E-postaları Personel Rehberinden Güncelle'}
              </button>
            )}
            <button type="button" onClick={() => openEditor('new')} className={primaryButtonClass}>
              <UserPlus className="w-4 h-4" />
              Yeni Kullanıcı
            </button>
          </div>
        }
      />
      {!editing && <Alert kind="error" message={error} onClose={() => setError(null)} />}
      {!editing && <Alert kind="success" message={syncMessage} onClose={() => setSyncMessage(null)} />}

      <input
        type="search"
        aria-label="Kullanıcı ara"
        placeholder="Ad, e-posta veya personel no ile ara"
        value={search}
        onChange={(e) => setSearch(e.target.value)}
        className={`${inputClass} mb-4 max-w-sm`}
      />

      <div className="mb-3 flex flex-wrap items-center gap-2">
        <button
          type="button"
          onClick={() => setSelected(new Set(selectable.filter((u) => u.mustChangePassword).map((u) => u.id)))}
          className={secondaryButtonClass}
        >
          Şifre değişikliği bekleyenleri seç
        </button>
        {selected.size > 0 && (
          <button type="button" onClick={() => setSelected(new Set())} className={secondaryButtonClass}>
            Seçimi temizle
          </button>
        )}
        <button
          type="button"
          disabled={selectedUsers.length === 0}
          onClick={() => setSending(true)}
          className={primaryButtonClass}
        >
          <Mail className="w-4 h-4" />
          Giriş bilgisi gönder ({selectedUsers.length})
        </button>
      </div>

      <Card className="overflow-x-auto">
        <table className="w-full">
          <thead className="bg-gray-50/80 border-b border-gray-100">
            <tr>
              <th className={`${thClass} w-10`}>
                <input
                  type="checkbox"
                  aria-label="Görünen tüm personeli seç"
                  checked={allVisibleSelected}
                  disabled={selectable.length === 0}
                  onChange={(e) =>
                    setSelected((prev) => {
                      const next = new Set(prev);
                      for (const u of selectable) {
                        if (e.target.checked) next.add(u.id);
                        else next.delete(u.id);
                      }
                      return next;
                    })
                  }
                />
              </th>
              <th className={thClass}>Ad Soyad</th>
              <th className={thClass}>E-posta / Personel No</th>
              <th className={thClass}>Kadro Bölümü</th>
              <th className={thClass}>Durum</th>
              <th className={thClass}>İşlemler</th>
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
            {!isLoading && visible.length === 0 && (
              <tr>
                <td className={`${tdClass} text-gray-500`} colSpan={6}>
                  Kullanıcı bulunamadı.
                </td>
              </tr>
            )}
            {visible.map((u) => (
              <tr key={u.id} className={u.isActive ? '' : 'opacity-60'}>
                <td className={tdClass}>
                  {canSelect(u) && (
                    <input
                      type="checkbox"
                      aria-label={`${u.fullName} seç`}
                      checked={selected.has(u.id)}
                      onChange={() => toggle(u.id)}
                    />
                  )}
                </td>
                <td className={tdClass}>
                  <div className="font-semibold">
                    {u.title ? `${u.title} ` : ''}
                    {u.fullName}
                  </div>
                  <div className="mt-1 flex flex-wrap gap-1">
                    {u.isFacultyManagement && (
                      <span className="px-1.5 py-0.5 rounded bg-amber-50 border border-amber-200 text-[10px] font-semibold text-amber-800">
                        Dekanlık
                      </span>
                    )}
                    {u.headOfDepartmentIds.length > 0 && (
                      <span className="px-1.5 py-0.5 rounded bg-amber-50 border border-amber-200 text-[10px] font-semibold text-amber-800">
                        Bölüm Başkanı
                      </span>
                    )}
                    {u.mustChangePassword && (
                      <span className="px-1.5 py-0.5 rounded bg-gray-50 border border-gray-200 text-[10px] font-medium text-gray-600">
                        Şifre değişikliği bekleniyor
                      </span>
                    )}
                  </div>
                </td>
                <td className={tdClass}>
                  <div>{u.email}</div>
                  <div className="text-gray-500">{u.personnelId}</div>
                </td>
                <td className={tdClass}>{u.homeDepartmentName ?? '—'}</td>
                <td className={tdClass}>{u.isActive ? 'Aktif' : 'Pasif'}</td>
                <td className={tdClass}>
                  {u.id !== currentUser?.id && (u.isFacultyManagement || u.isHeadCandidate || u.headOfDepartmentIds.length > 0) ? (
                    // Kurumsal rol sahiplerini Dekanlık / Sistem Admini yönetir (backend 403 döner).
                    <span className="text-gray-500">Dekanlık yönetir</span>
                  ) : (
                    <div className="flex flex-wrap gap-1.5">
                      <button type="button" onClick={() => openEditor(u)} className={secondaryButtonClass}>
                        <Pencil className="w-3.5 h-3.5" />
                        Düzenle
                      </button>
                      {u.isActive && (
                        <button
                          type="button"
                          disabled={resetMutation.isPending}
                          onClick={() => {
                            if (window.confirm(`${u.fullName} için yeni geçici şifre oluşturulsun mu? Mevcut şifresi geçersiz olur.`)) {
                              resetMutation.mutate(u);
                            }
                          }}
                          className={secondaryButtonClass}
                        >
                          <KeyRound className="w-3.5 h-3.5" />
                          Geçici Şifre
                        </button>
                      )}
                      {u.id !== currentUser?.id && (
                        <button
                          type="button"
                          disabled={activeMutation.isPending}
                          onClick={() => {
                            if (
                              !u.isActive ||
                              window.confirm(`${u.fullName} pasifleştirilsin mi? Pasif kullanıcı giriş yapamaz.`)
                            ) {
                              activeMutation.mutate(u);
                            }
                          }}
                          className={u.isActive ? dangerButtonClass : secondaryButtonClass}
                        >
                          {u.isActive ? 'Pasifleştir' : 'Aktifleştir'}
                        </button>
                      )}
                      {u.id !== currentUser?.id && (
                        <button
                          type="button"
                          disabled={deleteMutation.isPending}
                          onClick={() => {
                            if (window.confirm(`${u.fullName} kalıcı olarak silinsin mi? Bu işlem geri alınamaz.`)) {
                              deleteMutation.mutate(u);
                            }
                          }}
                          className={dangerButtonClass}
                        >
                          Sil
                        </button>
                      )}
                    </div>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </Card>

      {sending && (
        <LoginCredentialsDialog
          users={selectedUsers}
          departmentName={departmentId === 'ALL' ? null : departments.find((d) => d.id === departmentId)?.name}
          onClose={() => setSending(false)}
          onSent={() => {
            setSelected(new Set());
            invalidate();
          }}
        />
      )}

      {editing && (
        <Modal title={editing === 'new' ? 'Yeni Kullanıcı' : 'Kullanıcıyı Düzenle'} onClose={() => setEditing(null)}>
          <Alert kind="error" message={error} />
          <form
            className="space-y-4"
            onSubmit={(e) => {
              e.preventDefault();
              saveMutation.mutate();
            }}
          >
            <Field label="Personel No" htmlFor="user-pid">
              <input
                id="user-pid"
                required
                maxLength={20}
                pattern="[0-9A-Za-z]+"
                value={form.personnelId}
                onChange={(e) => setForm({ ...form, personnelId: e.target.value })}
                className={inputClass}
              />
            </Field>
            <Field label="Unvan" htmlFor="user-title">
              <input
                id="user-title"
                maxLength={100}
                placeholder="Örn: Dr. Öğr. Üyesi"
                value={form.title ?? ''}
                onChange={(e) => setForm({ ...form, title: e.target.value })}
                className={inputClass}
              />
            </Field>
            <Field label="Ad Soyad" htmlFor="user-name">
              <input
                id="user-name"
                required
                maxLength={150}
                value={form.fullName}
                onChange={(e) => setForm({ ...form, fullName: e.target.value })}
                className={inputClass}
              />
            </Field>
            <Field label="E-posta" htmlFor="user-email">
              <input
                id="user-email"
                type="email"
                required
                maxLength={150}
                value={form.email}
                onChange={(e) => setForm({ ...form, email: e.target.value })}
                className={inputClass}
              />
            </Field>
            <Field label="Kadro Bölümü" htmlFor="user-dept">
              <select
                id="user-dept"
                required
                value={form.homeDepartmentId || ''}
                onChange={(e) => setForm({ ...form, homeDepartmentId: Number(e.target.value) })}
                className={inputClass}
              >
                <option value="">Seçin</option>
                {departments.map((d) => (
                  <option key={d.id} value={d.id}>
                    {d.name}
                  </option>
                ))}
              </select>
            </Field>
            <div className="flex justify-end gap-2 pt-2">
              <button type="button" onClick={() => setEditing(null)} className={secondaryButtonClass}>
                İptal
              </button>
              <button type="submit" disabled={saveMutation.isPending} className={primaryButtonClass}>
                {saveMutation.isPending ? 'Kaydediliyor...' : editing === 'new' ? 'Hesap Aç' : 'Kaydet'}
              </button>
            </div>
          </form>
        </Modal>
      )}
    </div>
  );
};

// ==================== ŞİFRE TALEPLERİ ====================

const RESET_STATUS_LABELS: Record<PasswordResetStatus, string> = {
  Pending: 'Bekleyenler',
  Approved: 'Onaylananlar',
  Rejected: 'Reddedilenler',
};

const PasswordResetsSection: React.FC<SectionProps & { onTemporaryPassword: (info: TemporaryPasswordInfo) => void }> = ({
  departmentId,
  onTemporaryPassword,
}) => {
  const queryClient = useQueryClient();
  const [status, setStatus] = useState<PasswordResetStatus>('Pending');
  const [error, setError] = useState<string | null>(null);

  const { data: requests = [], isLoading } = useQuery({
    queryKey: ['password-resets', status],
    queryFn: () => passwordResetsApi.list(status),
  });
  const visible = requests.filter((r) => departmentId === 'ALL' || r.homeDepartmentId === departmentId);

  const approveMutation = useMutation({
    mutationFn: (id: number) => passwordResetsApi.approve(id),
    onSuccess: (res) => {
      setError(null);
      queryClient.invalidateQueries({ queryKey: ['password-resets'] });
      approveMutation.reset();
      onTemporaryPassword({
        fullName: res.request.userFullName,
        email: res.request.userEmail,
        password: res.temporaryPassword,
        expiresAt: res.expiresAt,
      });
    },
    onError: (err) => setError(extractErrorMessage(err, 'Talep onaylanamadı.')),
  });

  const rejectMutation = useMutation({
    mutationFn: (id: number) => passwordResetsApi.reject(id),
    onSuccess: () => {
      setError(null);
      queryClient.invalidateQueries({ queryKey: ['password-resets'] });
    },
    onError: (err) => setError(extractErrorMessage(err, 'Talep reddedilemedi.')),
  });

  return (
    <div>
      <SectionHeader
        title="Şifre Sıfırlama Talepleri"
        description="Talepler kullanıcının kadro bölümünün başkanına düşer. Bölüm başkanı ve Dekanlık hesaplarının talepleri Dekanlık Paneli'nde işlenir."
      />
      <Alert kind="error" message={error} onClose={() => setError(null)} />

      <div className="mb-4 flex gap-1.5">
        {(Object.keys(RESET_STATUS_LABELS) as PasswordResetStatus[]).map((s) => (
          <button
            key={s}
            type="button"
            aria-pressed={status === s}
            onClick={() => setStatus(s)}
            className={`px-3.5 py-2 rounded-xl text-xs font-semibold border transition ${
              status === s ? 'bg-[#FFD600] border-[#E0B10F] text-gray-900' : 'bg-white border-gray-200 text-gray-700 hover:bg-gray-50'
            }`}
          >
            {RESET_STATUS_LABELS[s]}
          </button>
        ))}
      </div>

      <Card className="overflow-x-auto">
        <table className="w-full">
          <thead className="bg-gray-50/80 border-b border-gray-100">
            <tr>
              <th className={thClass}>Kullanıcı</th>
              <th className={thClass}>Talep Tarihi</th>
              <th className={thClass}>{status === 'Pending' ? 'İşlem' : 'İşleyen'}</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-gray-100">
            {isLoading && (
              <tr>
                <td className={tdClass} colSpan={3}>
                  Yükleniyor...
                </td>
              </tr>
            )}
            {!isLoading && visible.length === 0 && (
              <tr>
                <td className={`${tdClass} text-gray-500`} colSpan={3}>
                  Bu durumda talep yok.
                </td>
              </tr>
            )}
            {visible.map((r) => (
              <tr key={r.id}>
                <td className={tdClass}>
                  <div className="font-semibold">{r.userFullName}</div>
                  <div className="text-gray-500">
                    {r.userEmail} · {r.personnelId}
                  </div>
                </td>
                <td className={tdClass}>{new Date(r.requestDate).toLocaleString('tr-TR')}</td>
                <td className={tdClass}>
                  {r.status === 'Pending' ? (
                    <div className="flex gap-1.5">
                      <button
                        type="button"
                        disabled={approveMutation.isPending}
                        onClick={() => approveMutation.mutate(r.id)}
                        className={primaryButtonClass}
                      >
                        Onayla ve geçici şifre üret
                      </button>
                      <button
                        type="button"
                        disabled={rejectMutation.isPending}
                        onClick={() => rejectMutation.mutate(r.id)}
                        className={dangerButtonClass}
                      >
                        Reddet
                      </button>
                    </div>
                  ) : (
                    <span>
                      {r.processedByFullName ?? '—'}
                      {r.processedAt && ` · ${new Date(r.processedAt).toLocaleString('tr-TR')}`}
                    </span>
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

// ==================== KATALOG DERSLER ====================

export const CatalogSection: React.FC<SectionProps & { departments: DepartmentRefDto[] }> = ({
  departments,
  departmentId,
}) => {
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const [error, setError] = useState<string | null>(null);
  const [editing, setEditing] = useState<CatalogCourseDto | 'new' | null>(null);
  const [expanded, setExpanded] = useState<number | null>(null);
  const [form, setForm] = useState<SaveCatalogCourseRequest>({ departmentId: 0, courseCode: '', courseName: '' });
  const scopeIds = new Set(departments.map((d) => d.id));
  const selectedDept = departmentId === 'ALL' ? null : departmentId;

  const { data: courses = [], isLoading } = useQuery({
    queryKey: ['catalog-courses', departmentId],
    queryFn: () => catalogCoursesApi.list(departmentId === 'ALL' ? undefined : { departmentId }),
  });

  // GET /departments is open to every signed-in user, so a head can read the program id too.
  const { data: allDepartments = [] } = useQuery({ queryKey: ['departments'], queryFn: () => departmentsApi.list() });
  const deptInfo = allDepartments.find((d) => d.id === selectedDept);

  const { data: currentImport } = useQuery({
    queryKey: ['bologna-import-current', selectedDept],
    queryFn: () => bolognaImportsApi.current(selectedDept!),
    enabled: selectedDept !== null && scopeIds.has(selectedDept),
  });

  const startImportMutation = useMutation({
    mutationFn: () => bolognaImportsApi.start(selectedDept!),
    onSuccess: (s) => {
      queryClient.invalidateQueries({ queryKey: ['bologna-import-current'] });
      navigate(`/department/bologna-imports/${s.id}`);
    },
    onError: (err) => {
      const existing = getErrorCode(err) === 'IMPORT_IN_PROGRESS' ? getConflictBatchId(err) : undefined;
      if (existing) navigate(`/department/bologna-imports/${existing}`);
      else setError(extractErrorMessage(err, "Bologna'dan liste alınamadı."));
    },
  });

  const saveMutation = useMutation({
    mutationFn: () =>
      editing && editing !== 'new' ? catalogCoursesApi.update(editing.id, form) : catalogCoursesApi.create(form),
    onSuccess: () => {
      setError(null);
      setEditing(null);
      queryClient.invalidateQueries({ queryKey: ['catalog-courses'] });
    },
    onError: (err) => setError(extractErrorMessage(err, 'Ders kaydedilemedi.')),
  });

  // Shown as the start button's title so a disabled button explains itself.
  const startDisabledReason =
    selectedDept === null
      ? 'Önce bir bölüm seçin.'
      : !deptInfo?.bolognaProgramId
        ? 'Bu bölüm için Bologna program kimliği tanımlı değil.'
        : currentImport
          ? 'Bu bölüm için devam eden bir aktarım var.'
          : startImportMutation.isPending
            ? 'Bologna listesi alınıyor.'
            : undefined;

  const openEditor = (c: CatalogCourseDto | 'new') => {
    setError(null);
    setForm(
      c === 'new'
        ? { departmentId: departmentId === 'ALL' ? departments[0]?.id ?? 0 : departmentId, courseCode: '', courseName: '' }
        : {
            departmentId: c.departmentId,
            courseCode: c.courseCode,
            courseName: c.courseName,
            semester: c.semester,
            credit: c.credit,
            ects: c.ects,
          }
    );
    setEditing(c);
  };

  const numberOrNull = (v: string) => (v === '' ? null : Number(v));

  return (
    <div>
      <SectionHeader
        title="Katalog Dersler"
        description="Bölümün ders kataloğu. Dönemlik açılışlar Ders Açılışları sekmesinden yapılır."
        actions={
          <div className="flex gap-2">
            <button
              type="button"
              className={primaryButtonClass}
              onClick={() => navigate(`/department/bologna-term-setup${selectedDept ? `?departmentId=${selectedDept}` : ''}`)}
            >
              <CalendarCheck className="w-4 h-4" />
              Dönemi Bologna'dan Başlat
            </button>
            <button
              type="button"
              className={secondaryButtonClass}
              disabled={startDisabledReason !== undefined}
              title={startDisabledReason}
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
      />
      {!editing && <Alert kind="error" message={error} onClose={() => setError(null)} />}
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

      <Card className="overflow-x-auto">
        <table className="w-full">
          <thead className="bg-gray-50/80 border-b border-gray-100">
            <tr>
              <th className={thClass}>
                <span className="sr-only">Ayrıntılar</span>
              </th>
              <th className={thClass}>Kod</th>
              <th className={thClass}>Ders</th>
              <th className={thClass}>Bölüm</th>
              <th className={thClass}>Yarıyıl</th>
              <th className={thClass}>Kredi / AKTS</th>
              <th className={thClass}>Tür</th>
              <th className={thClass}>Çıktı sürümü</th>
              <th className={thClass}>Açılış</th>
              <th className={thClass}>
                <span className="sr-only">İşlemler</span>
              </th>
            </tr>
          </thead>
          <tbody className="divide-y divide-gray-100">
            {isLoading && (
              <tr>
                <td className={tdClass} colSpan={10}>
                  Yükleniyor...
                </td>
              </tr>
            )}
            {courses.map((c) => (
              <React.Fragment key={c.id}>
                <tr className={c.isActiveInCatalog === false ? 'opacity-60' : undefined}>
                  <td className={tdClass}>
                    <button
                      type="button"
                      aria-label={`${c.courseCode} ayrıntıları`}
                      aria-expanded={expanded === c.id}
                      aria-controls={`course-details-${c.id}`}
                      className="rounded-md p-1 focus:outline-none focus-visible:ring-2 focus-visible:ring-[#F5C518]"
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
                  <td className={tdClass}>
                    <CourseTypeBadge name={c.courseName} type={c.courseType} />
                  </td>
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
                  <tr id={`course-details-${c.id}`}>
                    <td className={`${tdClass} bg-gray-50/60`} colSpan={10}>
                      <OutcomeSetHistory courseId={c.id} canEdit={scopeIds.has(c.departmentId)} />
                    </td>
                  </tr>
                )}
              </React.Fragment>
            ))}
          </tbody>
        </table>
      </Card>

      {editing && (
        <Modal title={editing === 'new' ? 'Yeni Katalog Dersi' : 'Katalog Dersini Düzenle'} onClose={() => setEditing(null)}>
          <Alert kind="error" message={error} />
          <form
            className="space-y-4"
            onSubmit={(e) => {
              e.preventDefault();
              saveMutation.mutate();
            }}
          >
            <Field label="Bölüm" htmlFor="course-dept">
              <select
                id="course-dept"
                required
                value={form.departmentId || ''}
                onChange={(e) => setForm({ ...form, departmentId: Number(e.target.value) })}
                className={inputClass}
              >
                <option value="">Seçin</option>
                {departments.map((d) => (
                  <option key={d.id} value={d.id}>
                    {d.name}
                  </option>
                ))}
              </select>
            </Field>
            <Field label="Ders Kodu" htmlFor="course-code">
              <input
                id="course-code"
                required
                placeholder="Örn: BIL301 veya 3301354"
                value={form.courseCode}
                onChange={(e) => setForm({ ...form, courseCode: e.target.value.toUpperCase() })}
                className={inputClass}
              />
            </Field>
            <Field label="Ders Adı" htmlFor="course-name">
              <input
                id="course-name"
                required
                maxLength={200}
                value={form.courseName}
                onChange={(e) => setForm({ ...form, courseName: e.target.value })}
                className={inputClass}
              />
            </Field>
            <div className="grid grid-cols-3 gap-3">
              <Field label="Yarıyıl" htmlFor="course-sem">
                <input
                  id="course-sem"
                  type="number"
                  min={1}
                  max={12}
                  value={form.semester ?? ''}
                  onChange={(e) => setForm({ ...form, semester: numberOrNull(e.target.value) })}
                  className={inputClass}
                />
              </Field>
              <Field label="Kredi" htmlFor="course-credit">
                <input
                  id="course-credit"
                  type="number"
                  min={0}
                  max={30}
                  value={form.credit ?? ''}
                  onChange={(e) => setForm({ ...form, credit: numberOrNull(e.target.value) })}
                  className={inputClass}
                />
              </Field>
              <Field label="AKTS" htmlFor="course-ects">
                <input
                  id="course-ects"
                  type="number"
                  min={0}
                  max={60}
                  step="0.5"
                  value={form.ects ?? ''}
                  onChange={(e) => setForm({ ...form, ects: numberOrNull(e.target.value) })}
                  className={inputClass}
                />
              </Field>
            </div>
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

// ==================== DERS AÇILIŞLARI ====================

export const OfferingsSection: React.FC<SectionProps & { departments: DepartmentRefDto[] }> = ({ departments, departmentId }) => {
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);
  const [termId, setTermId] = useState<number | null>(null);
  const [courseId, setCourseId] = useState<number | ''>('');
  const [responsibleFor, setResponsibleFor] = useState<Record<number, number | ''>>({});
  // Only the id is kept so the panel always renders the live offering from the list query.
  const [teamOfferingId, setTeamOfferingId] = useState<number | null>(null);
  const [deleteTarget, setDeleteTarget] = useState<OfferingDto | null>(null);
  const [selectedIds, setSelectedIds] = useState<Set<number>>(new Set());
  const [bulkConfirm, setBulkConfirm] = useState(false);
  const [bulkProgress, setBulkProgress] = useState<{ done: number; total: number } | null>(null);
  const { profile } = useAuth();

  const { data: terms = [] } = useQuery({ queryKey: ['terms'], queryFn: () => termsApi.list() });
  const writableTerms = terms.filter((t) => t.status === 'Draft' || t.status === 'Active');

  useEffect(() => {
    if (termId === null && terms.length > 0) {
      const initial = pickDefaultTerm(terms);
      if (initial) setTermId(initial.id);
    }
  }, [terms, termId]);

  const selectedTerm = terms.find((t) => t.id === termId);
  const termWritable = selectedTerm?.status === 'Draft' || selectedTerm?.status === 'Active';
  const scopeIds = new Set(departments.map((d) => d.id));

  const { data: offerings = [], isLoading } = useQuery({
    queryKey: ['offerings', { termId, mine: false }],
    queryFn: () => offeringsApi.list({ termId: termId ?? undefined, mine: false }),
    enabled: termId !== null,
  });
  const visible = offerings.filter(
    (o) => scopeIds.has(o.departmentId) && (departmentId === 'ALL' || o.departmentId === departmentId)
  );
  const teamOffering = teamOfferingId === null ? undefined : offerings.find((o) => o.id === teamOfferingId);

  // Only offerings of an open term without exams can be deleted (student results are never removed this way).
  const deletable = termWritable ? visible.filter((o) => o.examCount === 0) : [];
  const selected = deletable.filter((o) => selectedIds.has(o.id));
  const allSelected = deletable.length > 0 && selected.length === deletable.length;
  const toggleSelected = (id: number) =>
    setSelectedIds((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });

  useEffect(() => {
    setSelectedIds(new Set());
  }, [termId, departmentId]);

  const { data: catalog = [] } = useQuery({
    queryKey: ['catalog-courses', departmentId],
    queryFn: () => catalogCoursesApi.list(departmentId === 'ALL' ? undefined : { departmentId }),
  });
  const openable = catalog.filter(
    (c) => scopeIds.has(c.departmentId) && !offerings.some((o) => o.courseId === c.id)
  );

  const { data: directory = [] } = useQuery({ queryKey: ['user-directory'], queryFn: () => usersApi.directory() });

  const createMutation = useMutation({
    mutationFn: () => offeringsApi.create({ courseId: Number(courseId), termId: Number(termId) }),
    onSuccess: (o) => {
      setError(null);
      setSuccess(`${o.courseCode} dersi ${o.academicYear} dönemine açıldı. Şimdi sorumlu öğretim elemanı atayın.`);
      setCourseId('');
      queryClient.invalidateQueries({ queryKey: ['offerings'] });
      queryClient.invalidateQueries({ queryKey: ['catalog-courses'] });
    },
    onError: (err) => setError(extractErrorMessage(err, 'Ders açılamadı.')),
  });

  const deleteMutation = useMutation({
    mutationFn: (o: OfferingDto) => offeringsApi.remove(o.id),
    onSuccess: (_, o) => {
      setError(null);
      setDeleteTarget(null);
      setSuccess(`${o.courseCode} ${o.courseName} açılışı silindi. Ders katalogda kalır; gerekirse yeniden açabilirsiniz.`);
      queryClient.invalidateQueries({ queryKey: ['offerings'] });
      queryClient.invalidateQueries({ queryKey: ['catalog-courses'] });
    },
    onError: (err) => {
      setDeleteTarget(null);
      setError(extractErrorMessage(err, 'Ders açılışı silinemedi.'));
    },
  });

  const bulkDeleteMutation = useMutation({
    mutationFn: async (targets: OfferingDto[]) => {
      // One request per offering, so each passes the same authorization and exam checks as a single delete.
      const failed: string[] = [];
      let deleted = 0;
      setBulkProgress({ done: 0, total: targets.length });
      for (const [index, o] of targets.entries()) {
        try {
          await offeringsApi.remove(o.id);
          deleted++;
        } catch (err) {
          failed.push(`${o.courseCode}: ${extractErrorMessage(err, 'silinemedi')}`);
        }
        setBulkProgress({ done: index + 1, total: targets.length });
      }
      return { deleted, failed };
    },
    onSuccess: ({ deleted, failed }) => {
      setBulkConfirm(false);
      setBulkProgress(null);
      setSelectedIds(new Set());
      queryClient.invalidateQueries({ queryKey: ['offerings'] });
      queryClient.invalidateQueries({ queryKey: ['catalog-courses'] });
      setSuccess(deleted > 0 ? `${deleted} ders açılışı silindi. Dersler katalogda kalır.` : null);
      setError(failed.length > 0 ? `Silinemeyenler — ${failed.join(' · ')}` : null);
    },
    onError: (err) => {
      setBulkConfirm(false);
      setBulkProgress(null);
      setError(extractErrorMessage(err, 'Toplu silme tamamlanamadı.'));
    },
  });

  const responsibleMutation = useMutation({
    mutationFn: ({ offeringId, userId }: { offeringId: number; userId: number }) =>
      offeringsApi.addResponsible(offeringId, userId),
    onSuccess: (o) => {
      setError(null);
      setSuccess(`${o.courseCode} için sorumlu atandı.`);
      setResponsibleFor((prev) => ({ ...prev, [o.id]: '' }));
      queryClient.invalidateQueries({ queryKey: ['offerings'] });
      queryClient.setQueryData(['offering', o.id], o);
    },
    onError: (err) => setError(extractErrorMessage(err, 'Sorumlu atanamadı.')),
  });

  return (
    <div>
      <SectionHeader
        title="Ders Açılışları"
        description="Katalogdaki bir dersi döneme açın ve ders ekibini düzenleyin (sorumlu ve yardımcı öğretim elemanları)."
        actions={
          <button
            type="button"
            className={primaryButtonClass}
            onClick={() =>
              navigate(`/department/bologna-term-setup${departmentId !== 'ALL' ? `?departmentId=${departmentId}` : ''}`)
            }
          >
            <CalendarCheck className="w-4 h-4" />
            Dönemi Bologna'dan Başlat
          </button>
        }
      />
      <Alert kind="error" message={error} onClose={() => setError(null)} />
      <Alert kind="success" message={success} onClose={() => setSuccess(null)} />

      <div className="mb-4 flex flex-wrap items-center gap-3">
        <label htmlFor="offering-term" className="text-xs font-semibold text-gray-700">
          Dönem:
        </label>
        <select
          id="offering-term"
          value={termId ?? ''}
          onChange={(e) => setTermId(Number(e.target.value))}
          className="rounded-xl border border-gray-200 bg-white px-3.5 py-2 text-xs font-medium focus:outline-none focus:ring-2 focus:ring-[#F5C518]"
        >
          {terms.map((t) => (
            <option key={t.id} value={t.id}>
              {t.label} ({TERM_STATUS_LABELS[t.status]})
            </option>
          ))}
        </select>
      </div>

      {termWritable ? (
        <Card className="p-5 mb-5">
          <form
            className="flex flex-wrap items-end gap-3"
            onSubmit={(e) => {
              e.preventDefault();
              createMutation.mutate();
            }}
          >
            <div className="flex-1 min-w-[240px]">
              <Field label="Açılacak ders" htmlFor="offering-course">
                <select
                  id="offering-course"
                  required
                  value={courseId}
                  onChange={(e) => setCourseId(e.target.value === '' ? '' : Number(e.target.value))}
                  className={inputClass}
                >
                  <option value="">Katalogdan ders seçin</option>
                  {openable.map((c) => (
                    <option key={c.id} value={c.id}>
                      {c.courseCode} — {c.courseName}
                    </option>
                  ))}
                </select>
              </Field>
            </div>
            <button type="submit" disabled={createMutation.isPending || courseId === ''} className={primaryButtonClass}>
              <Plus className="w-4 h-4" />
              Dersi Aç
            </button>
          </form>
        </Card>
      ) : (
        selectedTerm && (
          <p className="mb-5 text-xs text-gray-500">
            {TERM_STATUS_LABELS[selectedTerm.status]} dönemde ders açılamaz ve sorumlu atanamaz.
            {writableTerms.length > 0 && ' Taslak veya aktif bir dönem seçin.'}
          </p>
        )
      )}

      {termWritable && deletable.length > 0 && (
        <div className="mb-3 flex flex-wrap items-center gap-3">
          <button
            type="button"
            onClick={() => setBulkConfirm(true)}
            disabled={selected.length === 0 || bulkDeleteMutation.isPending}
            className={`${dangerButtonClass} disabled:opacity-40 disabled:cursor-not-allowed`}
          >
            <Trash2 className="w-4 h-4" />
            Seçilenleri Sil ({selected.length})
          </button>
          <span className="text-xs text-gray-500">
            Yalnızca sınavı olmayan dersler seçilebilir; seçilen her ders ayrı ayrı kontrol edilerek silinir.
          </span>
        </div>
      )}

      <Card className="overflow-x-auto">
        <table className="w-full">
          <thead className="bg-gray-50/80 border-b border-gray-100">
            <tr>
              {termWritable && (
                <th className={`${thClass} w-10`}>
                  <input
                    type="checkbox"
                    aria-label="Silinebilecek tüm dersleri seç"
                    checked={allSelected}
                    disabled={deletable.length === 0}
                    onChange={() => setSelectedIds(allSelected ? new Set() : new Set(deletable.map((o) => o.id)))}
                    className="h-4 w-4 accent-red-600"
                  />
                </th>
              )}
              <th className={thClass}>Ders</th>
              <th className={thClass}>Sorumlu</th>
              <th className={thClass}>Yardımcı</th>
              <th className={thClass}>Sınav</th>
              <th className={thClass} />
            </tr>
          </thead>
          <tbody className="divide-y divide-gray-100">
            {isLoading && (
              <tr>
                <td className={tdClass} colSpan={termWritable ? 6 : 5}>
                  Yükleniyor...
                </td>
              </tr>
            )}
            {!isLoading && visible.length === 0 && (
              <tr>
                <td className={`${tdClass} text-gray-500`} colSpan={termWritable ? 6 : 5}>
                  Bu dönemde açılmış ders yok.
                </td>
              </tr>
            )}
            {visible.map((o) => {
              const responsibles = o.staff.filter((s) => s.role === 'Responsible');
              const assistants = o.staff.filter((s) => s.role === 'Assistant');
              const pick = responsibleFor[o.id] ?? '';
              return (
                <tr key={o.id} className={selectedIds.has(o.id) ? 'bg-red-50/40' : undefined}>
                  {termWritable && (
                    <td className={`${tdClass} w-10`}>
                      <input
                        type="checkbox"
                        aria-label={`${o.courseCode} dersini seç`}
                        checked={selectedIds.has(o.id) && o.examCount === 0}
                        disabled={o.examCount > 0}
                        title={o.examCount > 0 ? 'Sınavı olan ders silinemez.' : undefined}
                        onChange={() => toggleSelected(o.id)}
                        className="h-4 w-4 accent-red-600 disabled:opacity-30"
                      />
                    </td>
                  )}
                  <td className={tdClass}>
                    <div className="font-semibold">{o.courseCode}</div>
                    <div className="text-gray-500">{o.courseName}</div>
                  </td>
                  <td className={tdClass}>
                    {responsibles.length > 0 ? (
                      responsibles.map((s) => <div key={s.id}>{s.fullName}</div>)
                    ) : (
                      <span className="text-red-600 font-medium">Atanmamış</span>
                    )}
                    {termWritable && (
                      <div className="mt-2 flex gap-1.5">
                        <select
                          aria-label={`${o.courseCode} için sorumlu seçin`}
                          value={pick}
                          onChange={(e) =>
                            setResponsibleFor((prev) => ({
                              ...prev,
                              [o.id]: e.target.value === '' ? '' : Number(e.target.value),
                            }))
                          }
                          className="rounded-lg border border-gray-200 px-2 py-1.5 text-[11px] max-w-[180px]"
                        >
                          <option value="">Sorumlu ekle…</option>
                          {directory
                            .filter((d) => !o.staff.some((s) => s.userId === d.id))
                            .map((d) => (
                              <option key={d.id} value={d.id}>
                                {d.fullName}
                              </option>
                            ))}
                        </select>
                        <button
                          type="button"
                          disabled={pick === '' || responsibleMutation.isPending}
                          onClick={() => pick !== '' && responsibleMutation.mutate({ offeringId: o.id, userId: pick })}
                          className={secondaryButtonClass}
                        >
                          Ata
                        </button>
                      </div>
                    )}
                  </td>
                  <td className={tdClass}>
                    {assistants.length > 0 ? assistants.map((s) => <div key={s.id}>{s.fullName}</div>) : '—'}
                  </td>
                  <td className={tdClass}>{o.examCount}</td>
                  <td className={tdClass}>
                    <div className="flex flex-wrap gap-1.5">
                      {termWritable && (
                        <button type="button" onClick={() => setTeamOfferingId(o.id)} className={secondaryButtonClass}>
                          <Users className="w-4 h-4" />
                          Ekibi düzenle
                        </button>
                      )}
                      <button type="button" onClick={() => navigate(`/offerings/${o.id}`)} className={secondaryButtonClass}>
                        Görüntüle
                      </button>
                      {termWritable && (
                        <button
                          type="button"
                          onClick={() => setDeleteTarget(o)}
                          disabled={o.examCount > 0}
                          title={
                            o.examCount > 0
                              ? 'Sınavı olan ders silinemez; öğrenci sonuçları korunur. Önce sınavları silin.'
                              : 'Yanlışlıkla açılan dersi bu dönemden kaldırır.'
                          }
                          className={`${dangerButtonClass} disabled:opacity-40 disabled:cursor-not-allowed`}
                        >
                          <Trash2 className="w-4 h-4" />
                          Sil
                        </button>
                      )}
                    </div>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </Card>

      {bulkConfirm && (
        <Modal title="Seçilen ders açılışlarını sil" onClose={() => !bulkDeleteMutation.isPending && setBulkConfirm(false)}>
          <p className="text-sm text-gray-700">
            <span className="font-semibold">{selected.length} ders açılışı</span> silinecek. Ders ekipleri ve
            değerlendirme planları da kaldırılır; dersler katalogda kalır. Her silme denetim kaydına yazılır.
          </p>
          <ul className="mt-3 max-h-48 overflow-y-auto rounded-lg border border-gray-100 bg-gray-50 p-2 text-xs text-gray-700">
            {selected.map((o) => (
              <li key={o.id}>
                {o.courseCode} — {o.courseName}
              </li>
            ))}
          </ul>
          {bulkProgress && (
            <p className="mt-3 text-xs text-gray-600" role="status">
              Siliniyor: {bulkProgress.done} / {bulkProgress.total}
            </p>
          )}
          <div className="mt-5 flex justify-end gap-2">
            <button
              type="button"
              onClick={() => setBulkConfirm(false)}
              disabled={bulkDeleteMutation.isPending}
              className={secondaryButtonClass}
            >
              Vazgeç
            </button>
            <button
              type="button"
              onClick={() => bulkDeleteMutation.mutate(selected)}
              disabled={bulkDeleteMutation.isPending || selected.length === 0}
              className={dangerButtonClass}
            >
              <Trash2 className="w-4 h-4" />
              {bulkDeleteMutation.isPending ? 'Siliniyor…' : `Evet, ${selected.length} dersi sil`}
            </button>
          </div>
        </Modal>
      )}

      {deleteTarget && (
        <Modal title="Ders açılışını sil" onClose={() => setDeleteTarget(null)}>
          <p className="text-sm text-gray-700">
            <span className="font-semibold">
              {deleteTarget.courseCode} {deleteTarget.courseName}
            </span>{' '}
            dersinin {deleteTarget.academicYear} açılışı silinecek. Ders ekibi ve değerlendirme planı da kaldırılır; ders
            katalogda kalır. Bu işlem denetim kaydına yazılır.
          </p>
          <div className="mt-5 flex justify-end gap-2">
            <button type="button" onClick={() => setDeleteTarget(null)} className={secondaryButtonClass}>
              Vazgeç
            </button>
            <button
              type="button"
              onClick={() => deleteMutation.mutate(deleteTarget)}
              disabled={deleteMutation.isPending}
              className={dangerButtonClass}
            >
              <Trash2 className="w-4 h-4" />
              {deleteMutation.isPending ? 'Siliniyor…' : 'Evet, sil'}
            </button>
          </div>
        </Modal>
      )}

      {teamOffering && (
        <Modal title={`${teamOffering.courseCode} — Ders Ekibi`} onClose={() => setTeamOfferingId(null)}>
          <OfferingTeamPanel offering={teamOffering} capabilities={getOfferingCapabilities(profile, teamOffering)} />
        </Modal>
      )}
    </div>
  );
};
