import React, { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Bot, Globe, KeyRound, Server, ShieldCheck, TriangleAlert, Plus } from 'lucide-react';
import { AppLayout } from '../components/AppLayout';
import {
  Alert,
  Card,
  Field,
  Modal,
  PanelShell,
  SectionHeader,
  inputClass,
  primaryButtonClass,
  secondaryButtonClass,
  dangerButtonClass,
  tdClass,
  thClass,
  type PanelTab,
} from '../components/PanelShell';
import { extractErrorMessage } from '../api/client';
import { aiApi } from '../api/ai';
import {
  AI_KEY_SOURCE_LABELS,
  systemAdminApi,
  type AdminAccountDto,
  type CreateManagerPayload,
  type DepartmentHeadSource,
} from '../api/systemAdmin';
import { useAuth } from '../context/AuthContext';
import type { CreateUserResponse } from '../types';

type AdminTab = 'accounts' | 'ai' | 'bologna' | 'system' | 'errors';

const TABS: PanelTab<AdminTab>[] = [
  {
    key: 'accounts',
    label: 'Yönetici Hesapları',
    icon: <ShieldCheck className="w-4 h-4" />,
    help: 'Dekanlık veya Sistem Admini hesabı açın, dekanı ve bölüm başkanlarını personel rehberinden getirin ya da elle girin, Dekanlık rolünü verin/alın, yönetici şifresini sıfırlayın. Öğretim elemanı şifreleri buradan sıfırlanmaz.',
  },
  {
    key: 'ai',
    label: 'Yapay Zekâ Ayarları',
    icon: <Bot className="w-4 h-4" />,
    help: 'Gemini API anahtarını ve modeli kaydedip “Bağlantıyı Test Et” ile doğrulayın. Anahtar yoksa sistem manuel modda çalışır.',
  },
  {
    key: 'bologna',
    label: 'Bologna Kaynağı',
    icon: <Globe className="w-4 h-4" />,
    help: 'Bologna site adresi değişirse yenisini yazıp kaydedin; kayıttan önce bağlantı test edilir.',
  },
  {
    key: 'system',
    label: 'Sistem Bilgisi',
    icon: <Server className="w-4 h-4" />,
    help: 'Uygulama sürümünü, veritabanını ve bekleyen migration\'ları kontrol edin.',
  },
  {
    key: 'errors',
    label: 'Hata Kayıtları',
    icon: <TriangleAlert className="w-4 h-4" />,
    help: 'Sistemde oluşan teknik hataları inceleyin.',
  },
];

const fmt = (iso?: string | null) => (iso ? new Date(iso).toLocaleString('tr-TR') : '—');

/**
 * Bilgi İşlem Yöneticisi (Sistem Admini, hoca geri bildirimi madde 12). Yönetici hesapları, yönetici şifre sıfırlama ve
 * teknik ayarlar. Akademik ekranlara (ders, sınav, not, rapor) erişimi yoktur.
 */
export const SystemAdminPage: React.FC = () => {
  const [tab, setTab] = useState<AdminTab>('accounts');
  return (
    <AppLayout breadcrumbs={[{ label: 'Sınav Değerlendirme Sistemi', to: '/system-admin' }, { label: 'Sistem Yönetimi' }]}>
      <PanelShell
        title="Sistem Yönetimi"
        help="Teknik yönetim ekranı: yönetici hesapları, yapay zekâ ve Bologna ayarları, sistem bilgisi ve hata kayıtları. Akademik verilere erişim yoktur."
        description="Bilgi İşlem Yöneticisi: yönetici hesapları, yönetici şifreleri ve teknik ayarlar. Bu rol akademik verilere erişemez."
        tabs={TABS}
        activeTab={tab}
        onTabChange={setTab}
      >
        {tab === 'accounts' && <AccountsSection />}
        {tab === 'ai' && <AiSettingsSection />}
        {tab === 'bologna' && <BolognaSourceSection />}
        {tab === 'system' && <SystemInfoSection />}
        {tab === 'errors' && <ErrorLogsSection />}
      </PanelShell>
    </AppLayout>
  );
};

const roleText = (a: AdminAccountDto) => {
  const parts: string[] = [];
  if (a.isSystemAdmin) parts.push('Sistem Admini');
  if (a.isFacultyManagement) parts.push('Dekanlık');
  if (a.headOfDepartments.length) parts.push(`Bölüm Başkanı (${a.headOfDepartments.join(', ')})`);
  return parts.join(' · ') || '—';
};

const HEAD_SOURCE_LABELS: Record<Exclude<DepartmentHeadSource, 'HasHead'>, string> = {
  Directory: 'Personel rehberinden alındı',
  NotInDirectory: 'Rehberde bulunamadı, elle girin',
  Unavailable: 'Personel rehberine ulaşılamadı, elle girin',
};

interface PersonForm {
  title: string;
  fullName: string;
  email: string;
  personnelId: string;
}

/** Dekan ya da bölüm başkanı satırı: hesap varsa kişiyi, yoksa (rehberden doldurulmuş) hesap açma formunu gösterir. */
const PersonRow: React.FC<{
  label: string;
  roleLabel: string;
  source: DepartmentHeadSource;
  currentName?: string | null;
  currentEmail?: string | null;
  prefill: { fullName?: string | null; title?: string | null; email?: string | null };
  blockedReason?: string;
  submit: (form: PersonForm) => Promise<CreateUserResponse>;
  onCreated: (email: string, password: string) => void;
}> = ({ label, roleLabel, source, currentName, currentEmail, prefill, blockedReason, submit, onCreated }) => {
  const qc = useQueryClient();
  const [error, setError] = useState<string | null>(null);
  const [form, setForm] = useState<PersonForm>({
    title: prefill.title ?? '',
    fullName: prefill.fullName ?? '',
    email: prefill.email ?? '',
    personnelId: '',
  });
  const create = useMutation({
    mutationFn: () => submit(form),
    onSuccess: (r) => {
      setError(null);
      onCreated(r.user.email, r.temporaryPassword);
      qc.invalidateQueries({ queryKey: ['admin-department-heads'] });
    },
    onError: (e) => setError(extractErrorMessage(e)),
  });

  if (source === 'HasHead') {
    return (
      <li className="py-3 text-xs">
        <p className="font-semibold text-gray-900">{label}</p>
        <p className="mt-0.5 text-gray-600">
          {roleLabel}: {currentName} ({currentEmail}) · <span className="text-emerald-700">Hesap var</span>
        </p>
      </li>
    );
  }

  const set = (key: keyof PersonForm) => (e: React.ChangeEvent<HTMLInputElement>) => setForm({ ...form, [key]: e.target.value });
  return (
    <li className="py-3 text-xs">
      <div className="flex flex-wrap items-center gap-2">
        <p className="font-semibold text-gray-900">{label}</p>
        <span
          className={`rounded-full px-2 py-0.5 text-[11px] font-semibold ${
            source === 'Directory' ? 'bg-emerald-50 text-emerald-800' : 'bg-amber-50 text-amber-800'
          }`}
        >
          {HEAD_SOURCE_LABELS[source]}
        </span>
      </div>
      <form
        className="mt-2 grid gap-2 md:grid-cols-[110px_1fr_1fr_120px_auto]"
        onSubmit={(e) => {
          e.preventDefault();
          create.mutate();
        }}
      >
        <input className={inputClass} placeholder="Unvan" aria-label={`${label} unvan`} value={form.title} onChange={set('title')} />
        <input className={inputClass} placeholder="Ad soyad" aria-label={`${label} ad soyad`} value={form.fullName} onChange={set('fullName')} required />
        <input className={inputClass} type="email" placeholder="Kurumsal e-posta" aria-label={`${label} e-posta`} value={form.email} onChange={set('email')} required />
        <input className={inputClass} placeholder="Personel no" aria-label={`${label} personel no`} value={form.personnelId} onChange={set('personnelId')} required />
        <button type="submit" className={primaryButtonClass} disabled={create.isPending || !!blockedReason}>
          {create.isPending ? 'Açılıyor…' : 'Hesap Aç'}
        </button>
      </form>
      {blockedReason && <p className="mt-1 text-amber-800">{blockedReason}</p>}
      {error && (
        <p className="mt-1 text-red-700" role="alert">
          {error}
        </p>
      )}
    </li>
  );
};

export const DepartmentHeadsCard: React.FC<{ onCreated: (email: string, password: string) => void; onClose: () => void }> = ({
  onCreated,
  onClose,
}) => {
  const { data, isLoading, isError, error } = useQuery({
    queryKey: ['admin-department-heads'],
    queryFn: systemAdminApi.departmentHeads,
    staleTime: 0,
  });
  const departments = data?.departments ?? [];
  const title = (t: string) => t.trim() || undefined;

  return (
    <Card className="p-4">
      <div className="flex items-start justify-between gap-2">
        <div>
          <h3 className="text-sm font-bold text-gray-900">Dekan ve Bölüm Başkanları</h3>
          <p className="mt-0.5 text-xs text-gray-500">
            Teknoloji Fakültesi dekanı ve bölüm başkanları selcuk.edu.tr personel rehberindeki görev bilgisinden doldurulur
            (Bologna’da bu bilgi yayımlanmıyor); rehberde yoksa elle girin. Personel numarası rehberde olmadığı için her zaman
            elle girilir. Hesap geçici şifreyle açılır.
          </p>
        </div>
        <button type="button" className={secondaryButtonClass} onClick={onClose}>
          Kapat
        </button>
      </div>
      {isLoading && <p className="mt-3 text-xs text-gray-500">Personel rehberi okunuyor…</p>}
      {isError && <Alert kind="error" message={extractErrorMessage(error)} />}
      {data && (
        <>
          <h4 className="mt-3 text-xs font-bold uppercase tracking-wide text-gray-500">Dekan</h4>
          <ul className="divide-y divide-gray-100">
            <PersonRow
              label="Teknoloji Fakültesi Dekanı"
              roleLabel="Dekan"
              source={data.dean.source}
              currentName={data.dean.currentName}
              currentEmail={data.dean.currentEmail}
              prefill={data.dean}
              submit={(f) =>
                systemAdminApi.createAccount({ ...f, title: title(f.title), role: 'FacultyManagement' })
              }
              onCreated={onCreated}
            />
          </ul>
          <h4 className="mt-3 text-xs font-bold uppercase tracking-wide text-gray-500">Bölüm başkanları</h4>
          {departments.length === 0 && (
            <p className="mt-2 rounded-xl border border-amber-200 bg-amber-50 p-3 text-xs text-amber-900" role="status">
              Sistemde bölüm yok ve rehberde bölüm başkanı bulunamadı. Dekanlık, Dekanlık Paneli → Bölümler sekmesinden
              bölümleri ekledikten sonra bölüm başkanları burada listelenir.
            </p>
          )}
          <ul className="divide-y divide-gray-100">
            {departments.map((row) => (
              <PersonRow
                key={row.departmentId ?? `rehber-${row.departmentName}`}
                label={row.departmentName}
                roleLabel="Başkan"
                source={row.source}
                currentName={row.currentHeadName}
                currentEmail={row.currentHeadEmail}
                prefill={row}
                blockedReason={
                  row.departmentId == null
                    ? 'Bölüm sistemde yok; Dekanlık, Dekanlık Paneli → Bölümler sekmesinden bölümü ekledikten sonra hesap açılabilir.'
                    : undefined
                }
                submit={(f) =>
                  systemAdminApi.createDepartmentHead({ ...f, title: title(f.title), departmentId: row.departmentId! })
                }
                onCreated={onCreated}
              />
            ))}
          </ul>
        </>
      )}
    </Card>
  );
};

const AccountsSection: React.FC = () => {
  const qc = useQueryClient();
  const { user } = useAuth();
  const [error, setError] = useState<string | null>(null);
  const [secret, setSecret] = useState<{ email: string; password: string } | null>(null);
  const [showCreate, setShowCreate] = useState(false);
  const [showHeads, setShowHeads] = useState(false);
  const [form, setForm] = useState<CreateManagerPayload>({ fullName: '', email: '', personnelId: '', role: 'FacultyManagement' });
  const { data = [], isLoading } = useQuery({ queryKey: ['admin-accounts'], queryFn: systemAdminApi.accounts });
  const refresh = () => qc.invalidateQueries({ queryKey: ['admin-accounts'] });

  const create = useMutation({
    mutationFn: () => systemAdminApi.createAccount(form),
    onSuccess: (r) => {
      setSecret({ email: r.user.email, password: r.temporaryPassword });
      setShowCreate(false);
      setForm({ fullName: '', email: '', personnelId: '', role: 'FacultyManagement' });
      setError(null);
      refresh();
    },
    onError: (e) => setError(extractErrorMessage(e)),
  });
  const reset = useMutation({
    mutationFn: (a: AdminAccountDto) => systemAdminApi.resetPassword(a.id).then((r) => ({ r, a })),
    onSuccess: ({ r, a }) => {
      setSecret({ email: a.email, password: r.temporaryPassword });
      setError(null);
      refresh();
    },
    onError: (e) => setError(extractErrorMessage(e)),
  });
  const toggleFaculty = useMutation({
    mutationFn: (a: AdminAccountDto) => systemAdminApi.setFacultyManagement(a.id, !a.isFacultyManagement),
    onSuccess: () => { setError(null); refresh(); },
    onError: (e) => setError(extractErrorMessage(e)),
  });
  const remove = useMutation({
    mutationFn: (a: AdminAccountDto) => systemAdminApi.deleteAccount(a.id),
    onSuccess: () => { setError(null); refresh(); },
    onError: (e) => setError(extractErrorMessage(e)),
  });
  const toggleActive = useMutation({
    mutationFn: (a: AdminAccountDto) => systemAdminApi.setActive(a.id, !a.isActive),
    onSuccess: () => { setError(null); refresh(); },
    onError: (e) => setError(extractErrorMessage(e)),
  });

  return (
    <div className="space-y-4">
      <SectionHeader
        title="Yönetici Hesapları"
        description="Dekanlık (müdürlük), Bölüm Başkanı ve Sistem Admini hesapları. Yeni hesaplar geçici şifreyle açılır ve ilk girişte şifre değiştirilmek zorundadır."
        actions={
          <div className="flex flex-wrap gap-2">
            <button type="button" className={secondaryButtonClass} onClick={() => setShowHeads(true)}>
              <Globe className="w-4 h-4" aria-hidden="true" /> Dekan ve Bölüm Başkanlarını Getir
            </button>
            <button type="button" className={primaryButtonClass} onClick={() => setShowCreate(true)}>
              <Plus className="w-4 h-4" aria-hidden="true" /> Yeni Yönetici Hesabı
            </button>
          </div>
        }
      />
      <Alert kind="error" message={error} onClose={() => setError(null)} />
      {secret && (
        <div className="rounded-xl border border-emerald-200 bg-emerald-50 p-4 text-sm" role="status">
          <p className="font-semibold text-emerald-900">Geçici şifre oluşturuldu: {secret.email}</p>
          <p className="mt-1 font-mono text-base tracking-wider text-emerald-900">{secret.password}</p>
          <p className="mt-1 text-xs text-emerald-800">
            Şifre yalnızca bu kez gösterilir. Kişiye güvenli bir kanaldan iletin; ilk girişte değiştirmesi istenecektir.
          </p>
          <button type="button" className={`${secondaryButtonClass} mt-2`} onClick={() => setSecret(null)}>
            Tamam
          </button>
        </div>
      )}
      {showHeads && (
        <DepartmentHeadsCard
          onCreated={(email, password) => {
            setSecret({ email, password });
            setError(null);
            refresh();
          }}
          onClose={() => setShowHeads(false)}
        />
      )}
      <Card className="overflow-x-auto">
        <table className="min-w-full">
          <thead>
            <tr>
              <th className={thClass}>Ad soyad</th>
              <th className={thClass}>E-posta</th>
              <th className={thClass}>Rol</th>
              <th className={thClass}>Durum</th>
              <th className={thClass}>İşlemler</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-gray-100">
            {isLoading && (
              <tr><td className={tdClass} colSpan={5}>Yükleniyor…</td></tr>
            )}
            {data.map((a) => (
              <tr key={a.id}>
                <td className={tdClass}>{a.fullName}<div className="text-[11px] text-gray-400">{a.personnelId}</div></td>
                <td className={tdClass}>{a.email}</td>
                <td className={tdClass}>{roleText(a)}</td>
                <td className={tdClass}>
                  {a.isActive ? 'Aktif' : 'Pasif'}
                  {a.mustChangePassword && <div className="text-[11px] text-amber-700">Şifre değişikliği bekleniyor</div>}
                </td>
                <td className={tdClass}>
                  <div className="flex flex-wrap gap-1.5">
                    {a.id !== user?.id && (
                      <button type="button" className={secondaryButtonClass} onClick={() => reset.mutate(a)} disabled={reset.isPending}>
                        <KeyRound className="w-3.5 h-3.5" aria-hidden="true" /> Şifre Sıfırla
                      </button>
                    )}
                    {!a.isSystemAdmin && (
                      <button type="button" className={secondaryButtonClass} onClick={() => toggleFaculty.mutate(a)}>
                        {a.isFacultyManagement ? 'Dekanlık rolünü al' : 'Dekanlık rolü ver'}
                      </button>
                    )}
                    {a.id !== user?.id && (
                      <button type="button" className={a.isActive ? dangerButtonClass : secondaryButtonClass} onClick={() => toggleActive.mutate(a)}>
                        {a.isActive ? 'Pasifleştir' : 'Etkinleştir'}
                      </button>
                    )}
                    {a.id !== user?.id && (
                      <button
                        type="button"
                        className={dangerButtonClass}
                        disabled={remove.isPending}
                        onClick={() => {
                          if (window.confirm(`${a.fullName} kalıcı olarak silinsin mi? Bu işlem geri alınamaz.`)) remove.mutate(a);
                        }}
                      >
                        Sil
                      </button>
                    )}
                  </div>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </Card>
      <p className="text-xs text-gray-500">
        Öğretim elemanı hesapları ve şifreleri akademik birimde (Bölüm Başkanlığı / Dekanlık) yönetilir; Sistem Admini yalnızca yönetici hesaplarının şifresini sıfırlar.
      </p>

      {showCreate && (
        <Modal title="Yeni Yönetici Hesabı" onClose={() => setShowCreate(false)}>
          <form
            className="space-y-3"
            onSubmit={(e) => {
              e.preventDefault();
              create.mutate();
            }}
          >
            <Field label="Ad soyad" htmlFor="m-name">
              <input id="m-name" className={inputClass} value={form.fullName} onChange={(e) => setForm({ ...form, fullName: e.target.value })} required />
            </Field>
            <Field label="Kurumsal e-posta" htmlFor="m-email">
              <input id="m-email" type="email" className={inputClass} value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} required />
            </Field>
            <Field label="Personel numarası" htmlFor="m-pid">
              <input id="m-pid" className={inputClass} value={form.personnelId} onChange={(e) => setForm({ ...form, personnelId: e.target.value })} required />
            </Field>
            <Field label="Rol" htmlFor="m-role">
              <select id="m-role" className={inputClass} value={form.role} onChange={(e) => setForm({ ...form, role: e.target.value as CreateManagerPayload['role'] })}>
                <option value="FacultyManagement">Dekanlık / Müdürlük</option>
                <option value="SystemAdmin">Sistem Admini (Bilgi İşlem)</option>
              </select>
            </Field>
            <div className="flex justify-end gap-2 pt-2">
              <button type="button" className={secondaryButtonClass} onClick={() => setShowCreate(false)}>Vazgeç</button>
              <button type="submit" className={primaryButtonClass} disabled={create.isPending}>
                {create.isPending ? 'Oluşturuluyor…' : 'Hesabı Oluştur'}
              </button>
            </div>
          </form>
        </Modal>
      )}
    </div>
  );
};

const AiSettingsSection: React.FC = () => {
  const qc = useQueryClient();
  const [apiKey, setApiKey] = useState('');
  const [model, setModel] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);
  const { data } = useQuery({ queryKey: ['admin-ai'], queryFn: systemAdminApi.aiSettings });
  const save = useMutation({
    mutationFn: (payload: { apiKey?: string; clearKey?: boolean; model?: string }) => systemAdminApi.updateAiSettings(payload),
    onSuccess: (d) => {
      qc.setQueryData(['admin-ai'], d);
      setApiKey('');
      setModel(null);
      setError(null);
      setSuccess('Ayarlar kaydedildi.');
    },
    onError: (e) => { setSuccess(null); setError(extractErrorMessage(e)); },
  });
  const test = useMutation({
    mutationFn: systemAdminApi.testAi,
    onSuccess: (r) => {
      if (r.success) { setError(null); setSuccess(`${r.message} (model: ${r.model}${r.elapsedMs ? `, ${r.elapsedMs} ms` : ''})`); }
      else { setSuccess(null); setError(r.message); }
    },
    onError: (e) => setError(extractErrorMessage(e)),
  });
  const fromEnv = data?.keySource === 'Environment';

  return (
    <div className="space-y-4 max-w-3xl">
      <SectionHeader
        title="Yapay Zekâ Ayarları"
        description="Google Gemini API anahtarı ve model. Anahtar veritabanında şifreli saklanır, ekranda yalnızca son 4 karakteri gösterilir ve kaynak koda/GitHub'a yazılmaz."
      />
      <Alert kind="error" message={error} onClose={() => setError(null)} />
      <Alert kind="success" message={success} onClose={() => setSuccess(null)} />
      <Card className="p-5 space-y-2 text-sm">
        <div><span className="font-semibold">Anahtar kaynağı:</span> {data ? AI_KEY_SOURCE_LABELS[data.keySource] : '…'}</div>
        <div><span className="font-semibold">Kayıtlı anahtar:</span> <span className="font-mono">{data?.maskedKey ?? '—'}</span></div>
        <div><span className="font-semibold">Model:</span> {data?.model}</div>
        <div className="text-xs text-gray-500">Son değişiklik: {fmt(data?.updatedAt)} {data?.updatedBy ? `· ${data.updatedBy}` : ''}</div>
        {data?.storedKeyUnreadable && (
          <p className="text-xs text-red-700">Kayıtlı anahtar çözülemedi (sunucu gizli anahtarı değişmiş olabilir). Anahtarı yeniden girin.</p>
        )}
        {fromEnv && (
          <p className="text-xs text-amber-700">
            Anahtar sunucu ortam değişkeninden geliyor. Bu ekrandan yeni anahtar kaydederseniz o kullanılır; kayıtlı anahtarı
            silerseniz yeniden ortam değişkenindeki anahtara dönülür.
          </p>
        )}
        {data?.keySource === 'None' && (
          <p className="text-xs text-gray-600">Anahtar tanımlı değilken sistem manuel modda eksiksiz çalışır; yapay zekâ düğmeleri “yapılandırılmamış” uyarısı verir.</p>
        )}
      </Card>
      <Card className="p-5 space-y-3">
        <Field label="Yeni API anahtarı" htmlFor="ai-key">
          <input
            id="ai-key"
            type="password"
            autoComplete="off"
            className={inputClass}
            value={apiKey}
            onChange={(e) => setApiKey(e.target.value)}
            placeholder="AIza…"
          />
        </Field>
        <Field label={`Model (boş: varsayılan ${data?.defaultModel ?? ''})`} htmlFor="ai-model">
          <input id="ai-model" className={inputClass} value={model ?? data?.model ?? ''} onChange={(e) => setModel(e.target.value)} />
        </Field>
        <div className="flex flex-wrap gap-2">
          <button
            type="button"
            className={primaryButtonClass}
            disabled={save.isPending || (!apiKey && model === null)}
            onClick={() => save.mutate({ apiKey: apiKey || undefined, model: model ?? undefined })}
          >
            Kaydet
          </button>
          <button type="button" className={secondaryButtonClass} disabled={test.isPending} onClick={() => test.mutate()}>
            {test.isPending ? 'Deneniyor…' : 'Bağlantıyı Test Et'}
          </button>
          {data?.keySource === 'AdminScreen' && (
            <button type="button" className={dangerButtonClass} onClick={() => save.mutate({ clearKey: true })}>
              Kayıtlı Anahtarı Sil
            </button>
          )}
        </div>
      </Card>
    </div>
  );
};

/**
 * Bologna site address (hoca isteği): if the university moves the Bologna site again, the new address is entered here
 * and course lists, outcomes and staff are read from it without a code change. A changed page layout still needs a
 * software update; the connection test makes that visible before saving.
 */
export const BolognaSourceSection: React.FC = () => {
  const qc = useQueryClient();
  const [address, setAddress] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);
  const [pendingWarning, setPendingWarning] = useState<string | null>(null);
  const { data } = useQuery({ queryKey: ['admin-bologna'], queryFn: systemAdminApi.bolognaSettings });
  const value = address ?? data?.baseUrl ?? '';

  const save = useMutation({
    mutationFn: (baseUrl: string) => systemAdminApi.updateBolognaSettings(baseUrl),
    onSuccess: (d) => {
      qc.setQueryData(['admin-bologna'], d);
      qc.invalidateQueries({ queryKey: ['bologna-source'] });
      setAddress(null);
      setPendingWarning(null);
      setError(null);
      setSuccess(d.isDefault ? `Varsayılan adrese dönüldü: ${d.baseUrl}` : `Bologna adresi kaydedildi: ${d.baseUrl}. Sonraki Bologna aktarımları bu adresten yapılır.`);
    },
    onError: (e) => { setSuccess(null); setError(extractErrorMessage(e)); },
  });
  const test = useMutation({
    mutationFn: (baseUrl: string) => systemAdminApi.testBologna({ baseUrl: baseUrl || undefined }),
  });

  /** 'ok', 'failed' (address valid but site not readable) or 'invalid' (server refused the address itself). */
  const runTest = async (): Promise<{ outcome: 'ok' | 'failed' | 'invalid'; message: string }> => {
    setPendingWarning(null);
    try {
      const r = await test.mutateAsync(value.trim());
      if (r.success) { setError(null); setSuccess(`${r.message}${r.elapsedMs ? ` (${r.elapsedMs} ms)` : ''}`); }
      else { setSuccess(null); setError(r.message); }
      return { outcome: r.success ? 'ok' : 'failed', message: r.message };
    } catch (e) {
      const message = extractErrorMessage(e);
      setSuccess(null);
      setError(message);
      return { outcome: 'invalid', message };
    }
  };

  /**
   * Saving runs the connection test first. An unreachable or unreadable site asks for confirmation; an address the
   * server rejects (format, local/private network) cannot be saved at all.
   */
  const trySave = async () => {
    const trimmed = value.trim();
    if (!trimmed) { save.mutate(''); return; }
    const result = await runTest();
    if (result.outcome === 'ok') save.mutate(trimmed);
    else if (result.outcome === 'failed') setPendingWarning(result.message);
  };

  const dirty = address !== null && address.trim() !== (data?.baseUrl ?? '');
  const busy = save.isPending || test.isPending;

  return (
    <div className="space-y-4 max-w-3xl">
      <SectionHeader
        title="Bologna Kaynağı"
        description="Ders listesi, ders öğrenme çıktıları ve öğretim elemanları bu adresteki Bologna sitesinden çekilir. Site adresi değişirse yeni adresi buraya girmeniz yeterlidir; kod değişikliği gerekmez."
      />
      <Alert kind="error" message={error} onClose={() => setError(null)} />
      <Alert kind="success" message={success} onClose={() => setSuccess(null)} />
      <Card className="p-5 space-y-2 text-sm">
        <div>
          <span className="font-semibold">Kullanılan adres:</span> <span className="font-mono">{data?.baseUrl ?? '…'}</span>{' '}
          {data && <span className="text-xs text-gray-500">({data.isDefault ? 'varsayılan' : 'bu ekrandan girildi'})</span>}
        </div>
        <div className="text-xs text-gray-500">Varsayılan: <span className="font-mono">{data?.defaultBaseUrl ?? '—'}</span></div>
        <div className="text-xs text-gray-500">Son değişiklik: {fmt(data?.updatedAt)} {data?.updatedBy ? `· ${data.updatedBy}` : ''}</div>
        <p className="text-xs text-amber-700">
          Yalnızca adres değiştiyse bu ekran yeterlidir. Bologna sitesinin sayfa yapısı (tablo ve başlıklar) değişirse okuyucunun
          yazılımda güncellenmesi gerekir; bu durumda bağlantı testi “ders okunamadı” uyarısı verir.
        </p>
      </Card>
      <Card className="p-5 space-y-3">
        <Field label="Bologna site adresi" htmlFor="bologna-url">
          <input
            id="bologna-url"
            type="url"
            inputMode="url"
            autoComplete="off"
            className={inputClass}
            value={value}
            maxLength={300}
            placeholder={data?.defaultBaseUrl ?? 'https://bolognayeni.selcuk.edu.tr'}
            onChange={(e) => { setAddress(e.target.value); setPendingWarning(null); }}
            aria-describedby="bologna-url-help"
          />
        </Field>
        <p id="bologna-url-help" className="text-[11px] text-gray-500">
          http(s) ile başlayan site adresi, ör. https://bolognayeni.selcuk.edu.tr. Bir ders planı sayfasının adresini
          (…/program/dersler) yapıştırırsanız site kısmı alınır. Boş bırakıp kaydederseniz varsayılan adrese dönülür.
        </p>
        {pendingWarning && (
          <div role="alert" className="rounded-md border border-amber-300 bg-amber-50 p-3 text-xs text-amber-900 space-y-2">
            <p><strong>Bağlantı testi başarısız.</strong> {pendingWarning} Bu adres kaydedilirse Bologna aktarımları başarısız olabilir.</p>
            <div className="flex gap-2">
              <button type="button" className={dangerButtonClass} disabled={busy} onClick={() => save.mutate(value.trim())}>
                Yine de Kaydet
              </button>
              <button type="button" className={secondaryButtonClass} onClick={() => setPendingWarning(null)}>
                Vazgeç
              </button>
            </div>
          </div>
        )}
        <div className="flex flex-wrap gap-2">
          <button type="button" className={primaryButtonClass} disabled={busy || !dirty} onClick={() => void trySave()}>
            {save.isPending ? 'Kaydediliyor…' : 'Kaydet'}
          </button>
          <button type="button" className={secondaryButtonClass} disabled={busy} onClick={() => void runTest()}>
            {test.isPending ? 'Deneniyor…' : 'Bağlantıyı Test Et'}
          </button>
          {data && !data.isDefault && (
            <button type="button" className={secondaryButtonClass} disabled={busy} onClick={() => save.mutate('')}>
              Varsayılana Dön
            </button>
          )}
        </div>
      </Card>
    </div>
  );
};

const SystemInfoSection: React.FC = () => {
  const { data } = useQuery({ queryKey: ['admin-system'], queryFn: systemAdminApi.systemInfo });
  const rows: [string, React.ReactNode][] = data
    ? [
        ['Ortam', data.environment],
        ['Sürüm', data.version],
        ['Veritabanı', data.databaseProvider],
        ['Uygulanan / bekleyen migration', `${data.appliedMigrations} / ${data.pendingMigrations}`],
        ['Aktif kullanıcı', data.activeUsers],
        ['Fakülte / bölüm', `${data.faculties} / ${data.departments}`],
        ['Son 7 gün hata kaydı', data.errorsLast7Days],
        ['Yapay zekâ anahtarı', AI_KEY_SOURCE_LABELS[data.aiKeySource]],
        ['Sunucu saati', fmt(data.serverTimeUtc)],
      ]
    : [];
  return (
    <div className="space-y-4 max-w-2xl">
      <SectionHeader title="Sistem Bilgisi" description="Sunucu ve veritabanı durumu. Yedekleme ve geri yükleme adımları docs/yedekleme-ve-geri-yukleme.md dosyasındadır." />
      <Card className="divide-y divide-gray-100">
        {rows.map(([k, v]) => (
          <div key={k} className="flex justify-between px-5 py-3 text-sm">
            <span className="text-gray-500">{k}</span>
            <span className="font-medium text-gray-900">{v}</span>
          </div>
        ))}
      </Card>
      <SmtpStatusCard />
    </div>
  );
};

/** SMTP durumu. Ayarlar yalnızca sunucu ortam değişkenlerinden (Smtp__Host, Smtp__From, ...) okunur. */
export const SmtpStatusCard: React.FC = () => {
  const { data } = useQuery({ queryKey: ['admin-email-status'], queryFn: systemAdminApi.emailStatus });
  if (!data) return null;
  const rows: [string, React.ReactNode][] = data.configured
    ? [
        ['Sunucu', `${data.host}:${data.port}`],
        ['Gönderen', data.from ?? '—'],
        ['SSL/TLS', data.enableSsl ? 'Açık' : 'Kapalı'],
        ['E-postada giriş sayfası adresi', data.loginUrlSet ? 'Var' : 'Yok (Smtp__LoginUrl tanımlı değil)'],
      ]
    : [];
  return (
    <Card className="divide-y divide-gray-100">
      <div className="flex justify-between px-5 py-3 text-sm">
        <span className="text-gray-500">E-posta (SMTP)</span>
        <span className={`font-medium ${data.configured ? 'text-green-700' : 'text-amber-700'}`}>
          {data.configured ? 'Yapılandırılmış' : 'Yapılandırılmamış'}
        </span>
      </div>
      {rows.map(([k, v]) => (
        <div key={k} className="flex justify-between px-5 py-3 text-sm">
          <span className="text-gray-500">{k}</span>
          <span className="font-medium text-gray-900">{v}</span>
        </div>
      ))}
      {!data.configured && (
        <p className="px-5 py-3 text-xs text-gray-600">
          Smtp__Host ve Smtp__From ortam değişkenleri tanımlı değil. Bölüm başkanlarının “Giriş bilgisi gönder” işlemi
          e-posta yerine indirilecek şifre listesi üretir.
        </p>
      )}
    </Card>
  );
};

const ErrorLogsSection: React.FC = () => {
  const { data, isLoading } = useQuery({ queryKey: ['error-logs'], queryFn: () => aiApi.errorLogs(1) });
  return (
    <div className="space-y-4">
      <SectionHeader title="Hata Kayıtları" description="Sunucuda oluşan beklenmeyen hatalar. Öğrenci adı veya not içermez." />
      <Card className="overflow-x-auto">
        <table className="min-w-full">
          <thead>
            <tr>
              <th className={thClass}>Zaman</th>
              <th className={thClass}>İstek</th>
              <th className={thClass}>Kod</th>
              <th className={thClass}>Hata</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-gray-100">
            {isLoading && <tr><td className={tdClass} colSpan={4}>Yükleniyor…</td></tr>}
            {!isLoading && (data?.items.length ?? 0) === 0 && (
              <tr><td className={tdClass} colSpan={4}>Kayıt yok.</td></tr>
            )}
            {data?.items.map((e) => (
              <tr key={e.id}>
                <td className={tdClass}>{fmt(e.occurredAt)}</td>
                <td className={tdClass}>{e.method} {e.path}</td>
                <td className={tdClass}>{e.statusCode}</td>
                <td className={tdClass}>{e.exceptionType}: {e.message}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </Card>
    </div>
  );
};
