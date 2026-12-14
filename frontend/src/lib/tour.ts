import type { MeProfileDto, UserInfoDto } from '../types';

/** One page of the first-login tour: what the panel is for and how to use it. */
export interface TourStep {
  /** Stable id, used by tests and as React key. */
  id: string;
  title: string;
  /** Where the panel is opened from, e.g. "Üst menü → Dekanlık Paneli". */
  where?: string;
  /** Short paragraphs or bullet lines. */
  lines: string[];
  /** Screen element the step points at (its `data-tour` value); without one the step is shown in the middle. */
  target?: TourTarget;
}

/** `data-tour` anchors in the top bar (AppLayout). Menu items use `nav-<NavItem key>`. */
export type TourTarget =
  | 'nav-dashboard'
  | 'nav-faculty'
  | 'nav-department'
  | 'nav-system-admin'
  | 'nav-audit'
  | 'view-switch'
  | 'user-menu';

export interface TourAnchorRect {
  top: number;
  bottom: number;
  left: number;
  width: number;
  height: number;
}

export interface TourPlacement {
  /** Popover box, in viewport pixels (position: fixed). */
  top: number;
  left: number;
  width: number;
  /** Arrow tip, measured from the popover's left edge. */
  arrowLeft: number;
}

/** Gap between the target and the popover (the arrow sits in it), and the margin kept from the window edge. */
export const TOUR_GAP = 12;
const EDGE = 8;
const ARROW_INSET = 20;

/**
 * Places the popover right below the target, centred on it but kept inside the window; the arrow keeps pointing
 * at the target's centre. Returns null when the target is not visible (hidden menu on a narrow screen).
 */
export function placeTourPopover(
  rect: TourAnchorRect | null | undefined,
  viewportWidth: number,
  maxWidth: number
): TourPlacement | null {
  if (!rect || rect.width <= 0 || rect.height <= 0) return null;
  const width = Math.min(maxWidth, viewportWidth - 2 * EDGE);
  const center = rect.left + rect.width / 2;
  const left = Math.min(Math.max(center - width / 2, EDGE), viewportWidth - width - EDGE);
  const arrowLeft = Math.min(Math.max(center - left, ARROW_INSET), width - ARROW_INSET);
  return { top: rect.bottom + TOUR_GAP, left, width, arrowLeft };
}

/** Session flag: the tour was closed in this browser session, so it does not reopen on navigation or refresh. */
export const tourSessionKey = (userId: number) => `selcuk_sds_tour_closed_${userId}`;

/**
 * The tour opens by itself only for a signed-in user who has a password, has never chosen "Bir daha gösterme"
 * (strictly `false`: an older cached user without the field does not trigger it) and has not closed it this session.
 */
export function shouldAutoOpenTour(user: UserInfoDto | null | undefined, profileReady: boolean): boolean {
  if (!user || user.mustChangePassword || !profileReady) return false;
  if (user.onboardingTourHidden !== false) return false;
  return sessionStorage.getItem(tourSessionKey(user.id)) === null;
}

export interface TourRoles {
  systemAdmin: boolean;
  faculty: boolean;
  head: boolean;
  responsible: boolean;
  assistant: boolean;
}

export function tourRoles(profile: MeProfileDto | null | undefined): TourRoles {
  const offerings = profile?.offerings ?? [];
  return {
    systemAdmin: !!profile?.user?.isSystemAdmin,
    faculty: !!profile?.isFacultyManagement,
    head: (profile?.headOfDepartments.length ?? 0) > 0,
    responsible: offerings.some((o) => o.role === 'Responsible'),
    assistant: offerings.some((o) => o.role === 'Assistant'),
  };
}

const ROLE_NAMES: [keyof TourRoles, string][] = [
  ['faculty', 'Dekanlık'],
  ['head', 'Bölüm Başkanı'],
  ['responsible', 'Öğretim Elemanı (dersin sorumlusu)'],
  ['assistant', 'Yardımcı'],
  ['systemAdmin', 'Sistem Admini'],
];

/**
 * Builds the tour for the account's real roles (not the current view). A person with several roles gets the steps
 * of each, in the order of the menu. Texts follow the user manuals and the real tab names.
 */
export function buildTourSteps(profile: MeProfileDto | null | undefined): TourStep[] {
  const roles = tourRoles(profile);
  const academic = roles.faculty || roles.head || roles.responsible || roles.assistant;
  const pureAdmin = roles.systemAdmin && !academic;
  const roleList = ROLE_NAMES.filter(([key]) => roles[key]).map(([, name]) => name);

  const steps: TourStep[] = [
    {
      id: 'welcome',
      title: 'Sınav Değerlendirme Sistemi’ne hoş geldiniz',
      lines: [
        roleList.length > 0
          ? `Hesabınızın rolleri: ${roleList.join(', ')}. Bu kısa tur, rolünüzle gördüğünüz panelleri sırayla tanıtır.`
          : 'Bu kısa tur, hesabınızla gördüğünüz ekranları sırayla tanıtır.',
        'İleri ve Geri düğmeleriyle ilerleyin; turu istediğiniz an kapatabilirsiniz.',
        'Ekranlardaki (?) simgelerine basarak o bölümde ne yapılacağını her zaman okuyabilirsiniz.',
      ],
    },
  ];

  if (roles.faculty) {
    steps.push(
      {
        id: 'faculty-panel',
        target: 'nav-faculty',
        title: 'Dekanlık Paneli',
        where: 'Üst menü → Dekanlık Paneli',
        lines: [
          'Dönemler: akademik yılı ve dönemi açın, tarihleri girin, dönemi sırayla Aktif → Kapalı → Arşiv yapın. “Fakülte raporu” buradadır.',
          'Bölümler: fakülte bölümlerini ve Bologna program kimliklerini yönetin.',
          'Kurumsal Roller: Bölüm Başkanı ve Dekanlık rollerini verin veya kaldırın.',
          'Not Politikası ve Optik Form Şablonu: harf aralıkları, başarı eşikleri, yürürlük dönemi ve optik çıktının alan konumları.',
        ],
      },
      {
        id: 'faculty-accounts',
        target: 'nav-faculty',
        title: 'Kurumsal Hesaplar, Şifre Talepleri ve Raporlar',
        where: 'Dekanlık Paneli → Kurumsal Hesaplar / Şifre Talepleri / Gönderilen Raporlar',
        lines: [
          'Kurumsal Hesaplar: başkan adayına geçici şifreyle hesap açın; Dekanlık, başkan ve aday hesaplarını düzenleyin, geçici şifre verin, pasifleştirin.',
          'Şifre Talepleri: başkanların ve Dekanlık hesaplarının “Şifremi Unuttum” taleplerini onaylayın veya reddedin.',
          'Gönderilen Raporlar: bölümlerin gönderdiği raporları inceleyin, gerekirse revizyon isteyin; bölüm ve dönem seçerek bölüm raporunu açın.',
          'Bölüm Paneli bölüm başkanlarına aittir; Dekanlık hesabıyla açılmaz.',
        ],
      }
    );
  }

  if (roles.head) {
    steps.push(
      {
        id: 'department-panel',
        target: 'nav-department',
        title: 'Bölüm Paneli',
        where: 'Üst menü → Bölüm Paneli',
        lines: [
          'Kullanıcılar: bölümünüzdeki öğretim elemanlarına hesap açın, düzenleyin; birden çok kişiyi seçip “Giriş bilgisi gönder” ile tek kullanımlık şifre gönderin.',
          'Şifre Talepleri: bölümünüzdeki personelin şifre sıfırlama taleplerini onaylayın veya reddedin.',
          'Katalog Dersler: dersleri Bologna’dan aktarın, farkları inceleyip onaylayın; öğrenme çıktısı sürümlerini görün.',
        ],
      },
      {
        id: 'department-offerings',
        target: 'nav-department',
        title: 'Ders açılışları ve raporlar',
        where: 'Bölüm Paneli → Ders Açılışları / Gönderilen Raporlar',
        lines: [
          '“Dönemi Bologna’dan Başlat” ile dönemin derslerini toplu açın; sorumlu ve yardımcı öğretim elemanlarını atayın.',
          'Yanlış açılan, sınavı olmayan dersi açık dönemde silebilirsiniz.',
          'Gönderilen Raporlar: öğretim elemanlarının gönderdiği raporları inceleyin ve gerekirse revizyon isteyin.',
        ],
      }
    );
  }

  if ((roles.faculty || roles.head) && (roles.responsible || roles.assistant)) {
    steps.push({
      id: 'view-switch',
      target: 'view-switch',
      title: 'Görünüm seçimi',
      where: 'Üst çubuk → Öğretim Elemanı / yönetim anahtarı',
      lines: [
        'Hem yönetim rolünüz hem de verdiğiniz dersler var. Üst çubuktaki anahtarla iki görünüm arasında geçiş yapın.',
        'Öğretim elemanı görünümünde yalnızca size atanmış dersler görünür; yönetim panelleri gizlenir.',
      ],
    });
  }

  if (!pureAdmin) {
    steps.push({
      id: 'courses',
      target: 'nav-dashboard',
      title: 'Derslerim',
      where: 'Üst menü → Derslerim',
      lines: roles.responsible || roles.assistant
        ? [
            'Seçili dönemde size atanmış dersler listelenir; kartın etiketi o dersteki rolünüzü gösterir (Sorumlu / Yardımcı).',
            'Bir derse tıklayınca Vize, Final, Bütünleme, Dönem Değerlendirme ve Sürekli İyileştirme kartları açılır. Sınavlar sırayla girilir.',
          ]
        : ['Yönetim görünümünde kapsamınızdaki dersleri buradan görüntüleyebilirsiniz.'],
    });
  }

  if (roles.responsible || roles.assistant) {
    steps.push({
      id: 'exam-wizard',
      target: 'nav-dashboard',
      title: 'Sınav girişi (5 adım)',
      where: 'Ders sayfası → sınav kartı → Yeni Sınav Girişi',
      lines: [
        '1. Dosya Yükleme: optik çıktı (.txt) ve sınıf listesi (.xlsx); klasik sınavda puan listesi.',
        '2. Cevap Anahtarı: optikten, yapay zekâ ile veya elle oluşturun; onay kutusunu işaretlemeden devam edilmez.',
        '3. Veri Eşleştirme: optik formlar öğrenci numarasıyla eşleşir; eşleşmeyenleri elle eşleştirin veya “Girmedi” yapın.',
        '4. Not Düzenleme: gerekirse puanı gerekçe yazarak düzeltin.',
        '5. Öğrenme Çıktıları: soruları çıktılarla eşleştirip sınavı tamamlayın; analiz raporu açılır.',
      ],
    });
  }

  if (roles.responsible) {
    steps.push({
      id: 'responsible',
      target: 'nav-dashboard',
      title: 'Analiz, dönem değerlendirmesi ve rapor',
      where: 'Ders sayfası → Analiz / Dönem Değerlendirme / Ders Ekibi',
      lines: [
        'Sınav analizinde ortalama, başarı oranı, puan dağılımı ve soru bazlı güçlük (p) ile ayırt edicilik (D) değerleri görünür.',
        'Dönem Değerlendirme: değerlendirme planını (gruplu ağırlıklar, bonus) kaydedin; harf notları hesaplanır.',
        'Raporu hazırlayıp “Bölüm Başkanlığına Gönder” ile gönderin; revizyon istenirse nedeni panelde görünür.',
        'Ders Ekibi sekmesinden yardımcı öğretim elemanı atayabilir veya kaldırabilirsiniz.',
      ],
    });
  }

  if (roles.assistant) {
    steps.push({
      id: 'assistant',
      target: 'nav-dashboard',
      title: 'Yardımcı olarak yapabilecekleriniz',
      where: 'Yardımcı olduğunuz dersin sayfası',
      lines: [
        'Sınav dosyalarını yükleyebilir, cevap anahtarını girebilir, eşleştirme ve not düzeltmesi yapabilirsiniz.',
        'Ders ekibini değiştirmek, değerlendirme planını onaylamak ve raporu göndermek dersin sorumlusuna aittir.',
        'Yaptığınız her işlem kendi adınızla işlem kayıtlarına yazılır.',
      ],
    });
  }

  if (roles.systemAdmin) {
    steps.push({
      id: 'system-admin',
      target: 'nav-system-admin',
      title: 'Sistem Yönetimi',
      where: 'Üst menü → Sistem Yönetimi',
      lines: [
        'Yönetici Hesapları: Dekanlık ve Sistem Admini hesaplarını açın, Dekanlık rolünü verin/alın, yönetici şifrelerini sıfırlayın.',
        'Yapay Zekâ Ayarları: Gemini API anahtarını ve modeli kaydedin, bağlantıyı test edin.',
        'Bologna Kaynağı: Bologna sitesinin adresini değiştirin ve bağlantıyı test edin.',
        'Sistem Bilgisi ve Hata Kayıtları: sürüm, veritabanı durumu ve teknik hatalar. Akademik verilere erişiminiz yoktur.',
      ],
    });
  }

  steps.push({
    id: 'audit',
    target: 'nav-audit',
    title: 'İşlem Kayıtları',
    where: 'Üst menü → İşlem Kayıtları',
    lines: [
      roles.faculty
        ? 'Fakültedeki tüm işlemleri görürsünüz.'
        : roles.head
          ? 'Bölümünüzdeki işlemleri görürsünüz.'
          : roles.responsible
            ? 'Kendi işlemlerinizi ve derslerinizdeki yardımcıların işlemlerini görürsünüz.'
            : 'Kendi işlemlerinizi görürsünüz.',
      'Kullanıcı, ders, işlem ve tarih filtresi uygulayıp kayıtları Excel olarak indirebilirsiniz.',
    ],
  });

  steps.push({
    id: 'finish',
    target: 'user-menu',
    title: 'Tur bitti',
    lines: [
      'Turu istediğiniz zaman sağ üstteki adınıza basıp “Turu tekrar başlat” ile yeniden açabilirsiniz.',
      '“Bir daha gösterme” kutusunu işaretlerseniz tur girişte kendiliğinden açılmaz.',
    ],
  });

  return steps;
}
