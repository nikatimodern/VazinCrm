# PreFactor card consolidation — stage 7

The implementation snapshots and remaining work in this historical record describe Stage 7. See the [current AccLevel checkpoint](ACCLEVEL-CHECKPOINT.md) for subsequent card migrations and release acceptance.

Baseline: a247e5929e982e8746818bd0bda83af90975b689. Stage 6.3 CI succeeded. Stage 7 implements the first unified visual design for user review, not migration of legacy consumers.

## Layout and decisions

- Retain the existing shared _PreFactorCards partial and shared action, progress, description and side-label partials; use the existing server-authorized view model and details. No duplicate card or duplicate operation DOM. Keep card IDs and the stage 6 reconciliation contract.
- White neutral surface, official teal/purple/danger tokens, compact facts and financial/customer panels, readable RTL layout. Container width governs layout: below 560px stack panels, above 560px pair them, above 850px place operation section beside the information. General icon actions remain separate. Existing role-specific layouts are unchanged. Existing three shared consumers (general cartable, customer profile, deal modal) inherit the design because they already call the same partial.
- Serial copy through existing helper; authorized link to the exact deal (existing dealId route), creation date, validity vs accepted date (actual Accepted + AcceptedDate), expiry and approval colors, both assigned experts. Keep official/export labels. The stored reference decision 25 calls for compact visible authorized production voucher numbers, without highlight.
- Preserve canonical final/paid/remaining and contextual supply projection; do not recalculate amounts or add profit. Keep eight stages and actual status text. Show one highest returned-stage label only during an actual backward move; show deletion label without overlay and suppress mutation controls. Closed reason and financial deal-lock notice remain visible. Encode new shared comment text and preserve line breaks; clamp longer text and allow expansion. Historic HTML data not sampled, so legacy markup may display literally on the new card; do not reintroduce raw rendering without safe-data review.
- Render operation sections only when applicable and permitted, expose disabled business blockers in text, preserve read-only statements and combined invoice controls. No extra grants. No new stage rule. Use one view-invoices button with ERP-only count; allow external-only invoice list and connector retry; neutral disabled when both empty. Customer profile reuses related-factor modal shell (not duplicate factor editor), preserving existing CrmFactors/Sepidar settings in both markup and modal query. External customer presentation always respects those settings. Existing scoped endpoints still determine visibility.
- Attachment count is the accepted-pre-factor attachment editor's exact type, filtered by Attachment.View Scope; external mapping count is actual non-pending local quotation mapping records with permitted parent transfer actions, not external invoice count. Batched projection by parent chunk; no per-card SQL. No new persistence or migration.

## Verification and remaining acceptance

Changed JS files parsed in V8. Existing CI builds Razor and runs regression tests; check final commit status separately. No live CRM browser, SQL, Sepidar or historical database access in this chat; do not claim visual acceptance or SQL/performance verification. Confirm 360/560/850+ px, split-pane widths, RTL/long labels, all 8 workflow stages, deleted/closed/invalid/returned states, no permissions, read-only supply/statement, external-only and error cases, linked customer/deal Scope, attachment and transfer counts and repeated modal open/close. Test customer settings combinations and actual external destination counts. Confirm existing assignment select interaction and no hidden/duplicate action controls. Stage 6 remaining performance baseline and browser tests remain open. No legacy role-card transfer, no stage 8/9/10, no DB or grant changes, no main merge.

Design details, spacing and visual composition are the first proposed implementation; user review of actual card is required before broad transfer.

## User review revision

The first design was rejected after actual screenshot review. Restore base factor-card theme and original icon toolbar, remove all original stage-7 style overrides and replace only compact controls/semantic fields. Close is the historical X icon in the toolbar with existing Close permission and shared handler; sales labels mention the sales manager; ordinary progress badges and serial copy are removed, approval date is date-only. Current actions and fixed document actions are separate compact groups; secondary actions (resends, sale-price editing, prior-stage undo/reject, production creation before production stage, production balance, undo completion) are in a collapsed native details panel. Keep all existing server rules and actions. No stage 8 or database change. Visual acceptance remains pending.


## Second UI review

Keep only statement and related invoice buttons visible in the fixed operation row. Use a bare disclosure chevron in the same row, with accessible title, native keyboard behavior, and no label. Group all authorized text operations into approval/completion, cancellation/referral, assignment/sending, pricing, and production. Render no empty groups. Rename referral operations to actual destination (verified in PreFactorService.AcceptOrRejectPreFactor and FactorController); direct undo retains cancellation wording. No backend changes. Browser acceptance pending.

## مصوبه نهایی نام‌گذاری عملیات برگشتی ـ 2026-12-07

جایگزین نام‌گذاری «ارجاع به...» و «لغو» در بازبینی‌های قبلی: مرحله ۱ «عدم تأیید تأمین»؛ مراحل ۲ و ۳ «رد تأیید تأمین» و «رد تأیید تأمین و بازگشت»؛ مرحله ۴ «عدم تأیید مدیر فروش»؛ مرحله ۵ «عدم تأیید مالی»؛ مرحله ۶ «رد تأیید مالی» و «رد تأیید مالی و بازگشت»؛ مرحله ۷ «رد اتمام کار». عنوان گروه «عدم تأیید و رد». فقط متن و عنوان گروه تغییر می‌کنند؛ رفتار، مجوز، مرحله و مسیر اکشن‌ها ثابت هستند.

## Third UI review

Fix inherited factor-button flex-grow; both fixed actions remain content-sized. Use compact Operations disclosure with rotating chevron and accessible tooltip, hide visual group headings (retain accessible section names), and wrap compact bordered groups without labels. Only the two explicit reject-and-return actions receive the solid danger style; ordinary reject/non-approval remains outline. Rename production action to حواله تولید. Extract the existing factor counted-action CSS to public site.css classes, reuse exact icon wrapper, zero-count behavior, and numeric data-title-right in factor and pre-factor cards; update the factor count refresh selector. No changes to handlers, permissions, or stage conditions.

## Fourth UI review

Restore foreground list skeletons (including initial cartable load and manual filter/search reads) with fresh guarded retries; post-mutation refresh remains in-place without skeletons. Add the existing PageSkeleton assets to customer layout and reuse them in customer/deal reads. Replace native details disclosure with Bootstrap collapse using a unique pass-type/record ID, standard accessible header and chevron, smooth height transition, reduced-motion support and open-state preservation on card reconciliation. Remove per-group boxes and use divider separation. Disable the invoice action when both authorized counts are zero even when external lookup is incomplete; preserve external-only invoices and explain ERP/external counts and partial lookup in title. Hide supply action for deleted, invalid, closed and other non-normal stages; no change to backend read or mutation rules. Previous CI was successful; new browser/SQL/connector acceptance pending.

## اصلاح نهایی شرط فعال بودن مشاهده فاکتورها

طبق دستور کاربر، دکمه مشاهده فاکتورها فقط زمانی فعال است که شمارنده فاکتورهای ERP قابل مشاهده بزرگ‌تر از صفر باشد. وجود فاکتور سپیدار یا ناقص بودن بررسی اتصال به‌تنهایی دکمه را فعال نمی‌کند. شمارنده و مجوزهای قبلی و محتوای پنل پس از باز شدن بدون تغییر هستند. این تصمیم جایگزین شرط فعال‌سازی پیشین است.

## بازبینی عملکرد آکاردئون و رنگ صورتحساب

کنترل عملیات در سمت راست ردیف و دو دکمه ثابت در سمت چپ، اندازه محتوا. Bootstrap Collapse این کارت با کنترل محلی و CSS Grid 0fr/1fr (۱۴۰ms، احترام به prefers-reduced-motion) جایگزین شود؛ بدون اندازه‌گیری اجباری ارتفاع و قفل زمان انیمیشن. پنل بسته inert و وضعیت باز در Refresh درجا محفوظ. دکمه صورتحساب یک رنگ معنایی یکپارچه داشته باشد: تأییدشده سبز، در انتظار زرد ملایم، ردشده قرمز ملایم، صفر خنثی و بدون مشتری غیرفعال. شمارنده داخل آن رنگ خود دکمه را به ارث ببرد؛ رنگ متضاد جداگانه نداشته باشد. شرط وضعیت صورتحساب، مجوز، اکشن‌ها و شرط ERP فاکتورها بدون تغییر. تست سرعت واقعی مرورگر باقی‌مانده.

## بازبینی نهایی آکاردئون و تفکیک عملیات ـ 2026-12-07

انیمیشن باز/بسته شدن و wrapper شبکه حذف شود؛ با hidden/inert فوراً نمایش یا پنهان شود، بدون محاسبه ارتفاع. دکمه مشخص عملیات با حاشیه و فلش، سمت راست؛ صورتحساب و فاکتورها سمت چپ. تأیید/عدم تأیید/رد/اتمام در یک گروه بدون Divider داخلی سمت راست؛ واگذاری و ارسال، بهای فروش و تأمین و تولید در سمت چپ با جداکننده بین گروه‌های موجود. توضیح کنار دکمه غیرفعال حذف، شرط disabled و title دلیل حفظ شود. هیچ تغییر قواعد تجاری، مجوز یا اکشن. تأیید کارایی واقعی در مرورگر باقی است.


## دکمه ثابت حواله تولید

دکمه حواله تولید در ردیف ثابت کنار فاکتورها و صورتحساب با آیکون و شمارش حواله‌های قابل مشاهده است؛ برای مرحله غیرمجاز ثبت (خارج از ۴، ۵، ۶، حذف یا سفارش تأیید مالی‌شده) غیرفعال. مرحله مجاز و صفر حواله قابل مشاهده با مجوز Create مستقیماً مودال ثبت موجود را در حالت فقط جدید باز می‌کند. در صورت وجود حواله قابل مشاهده، مودال جدید با همان GetAllHeadOrdersPartial صفحه Order/Index و کنترل Scope و مجوز باز شود. دکمه ثبت بالای مودال فقط با مجوز و شرط مرحله؛ ثبت جدید داده‌های قبلی را وارد payload نمی‌کند. عملیات ویرایش، حذف، وضعیت و درخواست وجه از مسیر مشترک و با Refresh درجا. کاربر صرفاً دارای View در مرحله مجاز می‌تواند فهرست موجود را ببیند، نه ثبت. آیکون مشاهده حواله قبلی برای دسترسی خواندنی خارج از مراحل ثبت حفظ می‌شود. بدون Migration و Merge. تست واقعی مرورگر و SQL باقی است.


## بازبینی مودال حواله تولید

مودال فهرست Large، هدر مطابق تم و بدون Badge قرمز؛ شمارنده ساده در سمت چپ نوار ثابت و دکمه «ثبت حواله جدید» سمت راست. کارت‌ها همان Partial مشترک در لیست تک‌ستونه. اصلاح ثبت جدید: در صورت وجود حواله قبلی از مسیر دستی (+) دریافت اقلام تولیدی استفاده شود؛ در ثبت اولیه گروه‌بندی تأمین حفظ می‌شود، اما نتیجه خالی گروه‌بندی به مسیر اقلام تولیدی پیش‌فاکتور برمی‌گردد (بدون ایجاد تأمین‌کننده ساختگی). خطای HTTP یا پاسخ نامعتبر به عنوان خطا باقی بماند، نه نتیجه خالی. بدون قلم تولیدی فرم خالی باز نشود. شناسه یکتای تب‌ها و شمارش پس از ایجاد DOM اصلاح شد. قواعد مجوز و مراحل ثابت.

### Related order modal transparency fix

The existing semantic color variables were declared only on #InvoiceListModalId, and --color-surface was absent. Share that palette with #preFactorOrdersModal, declare the white surface, and retain fallback values in the order modal rules. No business or sizing changes.

## بازبینی مسیر ورود به مودال حواله تولید

در مراحل مجاز قبلی و با مجوز مشاهده، دکمه حواله تولید همیشه مودال فهرست را باز کند؛ تعداد صفر هرگز ثبت را خودکار باز نمی‌کند. شمارنده سمت راست و ثبت حواله جدید سمت چپ نوار مودال. در فهرست خالی پیام «حواله تولیدی برای این پیش‌فاکتور یافت نشد.» و دکمه ثبت زیر آن فقط با مجوز و شرط ثبت. کاربر فقط دارای View نیز فهرست خالی را می‌بیند. هر دو دکمه ثبت از یک تابع با بازخوانی مجوز/شرط سرور استفاده کنند و هنگام دریافت اطلاعات هر دو موقتاً غیرفعال شوند. پس از ثبت یا حذف آخرین حواله، وضعیت خالی و شمارنده همگام شوند. مراحل ثبت قبلی و Backend بدون تغییر.

## مصوبه مشاهده مرتبط حواله تولید و قفل مالی سفارش

دکمه فقط با OrderHead.View؛ فعال اگر تعداد حواله‌های قابل مشاهده بیشتر از صفر یا شرایط مرحله‌ای ثبت برقرار باشد؛ مجوز ثبت در فعال‌سازی دخالت ندارد. ثبت داخل مودال فقط با مجوز Create، مراحل مجاز و سفارش تأیید مالی‌نشده. مشاهده و شمارنده حواله‌های مرتبط از ApplyPreFactorRelatedViewAsync (همان زیرساخت صورتحساب) با حفظ شروط و وابستگی‌های رکورد، Scope پیش‌فاکتور و عدم نمایش رکورد حذف‌شده. چاپ/دانلود از همان رابطه اعتبارسنجی‌شده؛ صفحه مستقل و عملیات تغییر همچنان Scope اختصاصی خود را دارند. قفل مالی سفارش در SQL policy به‌صورت اجباری مستقل از تنظیمات، و مسیر ثبت/تغییر اقلام و ثبت درخواست وجه جدید کنترل شود؛ مشاهده قبلی‌ها و چاپ آزاد با مجوز. قواعد مستقل تغییر درخواست‌های وجه قبلی تغییر نکند. تغییر مرحله پیش‌فاکتور فقط مانع ایجاد حواله جدید است، نه تغییر حواله موجود. تست مرورگر و SQL لازم است.

## بازبینی اکشن‌های کارت و نمایش وضعیت حواله

خطای تعریف تکراری متغیر الگوی pf در PreviewPrint رفع: query string زمینه پیش‌فاکتور یک بار محاسبه و در دانلود PDF/تصویر استفاده شود. دکمه عملیات در حالت بسته خنثی و باز مطابق رنگ تم قبلی، فلش SVG با چرخش ۱۸۰ درجه و Transition فقط رنگ/فلش ۱۵۰ms؛ نمایش پنل همچنان فوری با hidden و بدون انیمیشن ارتفاع. آیکون Dropdown قدیمی حواله تولید در کارت واحد حذف شود، چون همان OrderHead.View را داشت و مودال ثابت جایگزین آن است؛ عنوان وضعیت فعلی حواله در مودال افزوده شود تا همه اطلاعات قبلی (شماره حواله، شماره پیش‌فاکتور، تاریخ، وضعیت، مشاهده/چاپ) حفظ شوند. مسیرهای Legacy هنوز مهاجرت‌نکرده و Dropdown و مجوزهای آنها در این مرحله دست نخورند. بدون تغییر قواعد دسترسی.

### جایگاه وضعیت در مودال حواله‌های پیش‌فاکتور

فقط در passType=5، خط رنگی بالای کارت حواله با هدر باریک تمام‌عرض به رنگ همان وضعیت جایگزین شد؛ متن سفید عنوان مرحله بدون پیشوند «وضعیت» در سمت راست هدر نمایش داده می‌شود. از نوار اکشن‌ها حذف شد. صفحه مستقل حواله‌ها و سایر مصرف‌کنندگان Partial، مجوزها و اکشن‌ها بدون تغییر.

### چیدمان آکاردئون عملیات (بازبینی کاربر)

گروه A (تأیید، عدم تأیید، رد و اتمام) و گروه B (واگذاری و ارسال شامل ارسال مجدد) در سمت راست؛ گروه C (بهای تأمین و فروش) و گروه D (مانده تولید) در سمت چپ. گروه‌ها مستقل و با Divider از یکدیگر جدا می‌شوند، بدون کادر مستقل؛ گروه خالی رندر نشود. در عرض کم گروه‌ها امکان شکستن به ردیف بعد دارند. هیچ عنوان، شرط مرحله‌ای، مجوز، وضعیت disabled یا handler تغییر نمی‌کند. Select کارشناس همراه دکمه واگذاری در گروه B باقی بماند.

### شرط مرحله‌ای دکمه بهای تأمین

دکمه بهای تأمین در آکاردئون فقط در مراحل ۱ تا ۷ نمایش داده شود (همان بازه مرحله‌ای بهای فروش). در مرحله ۰ رندر نشود. سایر شروط مشاهده تأمین، تنظیمات، مجوزها، گروه C و نمایش اطلاعات مالی بدون تغییر.

### رنگ عملیات عدم تأیید (بازبینی کاربر)

عدم تأیید تأمین، عدم تأیید مدیر فروش و عدم تأیید مالی به دلیل بازگشت فرآیند، مانند عملیات «رد تأیید ... و بازگشت» با کلاس pf-compact-btn--return (قرمز توپر) نمایش داده شوند. رد تأیید تأمین، رد تأیید مالی و رد اتمام کار بدون بازگشت صریح، همچنان Outline باشند. فقط استایل تغییر کند؛ عنوان، شرایط و مجوزها و handler ثابت.

### اصلاح نمایش توضیحات کارت

قاعده قدیمی مخفی‌کردن اولین div بخش توضیحات صرفاً برای کارت غیرمشترک باقی بماند. در کارت مشترک اولین div خود متن CommentText (از جمله دلیل عدم تأیید/بازگشت)، دلیل بستن یا پیام تأیید مالی سفارش است، نه Divider تزئینی. نمایش در انتهای کارت حفظ شود؛ ذخیره دلیل، شروط نمایش و مجوزها بدون تغییر.

## جمع‌بندی جاری مرحله ۷ و تحویل به چت جدید ـ 2026-12-08

این جمع‌بندی بر بازبینی‌های قدیمی‌تر همین سند اولویت دارد؛ شماره ۹۳ مصوبه و سوابق تصمیم‌ها حفظ شده‌اند. وضعیت فعلی: مراحل ۱ تا ۷ پیاده‌سازی شده؛ ۸، ۹ و ۱۰ شروع نشده. کار بعدی انتقال مصرف‌کنندگان باقی‌مانده به کارت مشترک، با حفظ تب‌های فعلی تا مرحله ۹ است. پیش از انتقال گسترده، کنترل‌های پذیرش عملی و baseline باز را بررسی کنید.

- کارت مشترک: `Views/PreFactor/_PreFactorCards.cshtml` و Partialهای فرعی؛ سه مصرف‌کننده موجود کارتابل عمومی، پروفایل مشتری و مودال سفارش. تغییرات فقط برای همین مسیرها، مگر موارد مستند مشترک.
- ردیف ثابت: عملیات سمت راست، فاکتورها (فقط با شمارنده ERP مثبت فعال)، صورتحساب و حواله تولید سمت چپ؛ شمارنده داخل دکمه، رنگ معنایی صورتحساب. دکمه عملیات خنثی در حالت بسته، رنگ فعال در حالت باز؛ SVG فلش ۱۸۰ درجه، Transition فقط رنگ/فلش ۱۵۰ms؛ باز و بسته‌شدن پنل فوری با hidden/inert.
- آکاردئون: گروه A تأیید/عدم تأیید/رد و اتمام و گروه B واگذاری/ارسال سمت راست؛ گروه C بهای تأمین و فروش (هر دو مراحل ۱–۷) و گروه D مانده تولید سمت چپ؛ Divider بدون کادر گروه، گروه خالی رندر نشود. عدم تأیید تأمین، فروش و مالی و رد همراه با بازگشت قرمز توپر؛ رد تأیید ساده و رد اتمام Outline. علت disabled فقط title.
- حواله تولید: فقط با OrderHead.View؛ فعال اگر حواله قابل مشاهده وجود دارد یا شرط ثبت مرحله‌ای برقرار است. همیشه مودال فهرست، حتی صفر؛ مودال Large، تعداد راست، ثبت جدید چپ و Empty State دارای دکمه ثبت فقط با مجوز و شرط ثبت. شمارنده و مشاهده از Scope پیش‌فاکتور با ApplyPreFactorRelatedViewAsync؛ صفحه مستقل و تغییرات Scope مستقل. سفارش تأیید مالی‌شده مانع ثبت/تغییر حواله و درخواست وجه جدید؛ مشاهده/چاپ حفظ شود. آیکون Dropdown قدیمی فقط از کارت مشترک حذف شده؛ مصرف‌کنندگان legacy تا انتقال حفظ شوند. مودال از GetAllHeadOrdersPartial با passType=5 استفاده می‌کند؛ نوار عنوان مرحله فقط در این مودال، ارتفاع ۱۶px (595ea777). 
- توضیحات: در انتهای کارت؛ دلیل بازگشت در CommentText، با Razor encoding و قابلیت مشاهده بیشتر. مخفی‌شدن اولین div ناشی از CSS legacy در 707550ff رفع شد؛ دلیل بسته شدن و پیام قفل مالی نیز مشمول همان اصلاح هستند. داده تاریخی HTML هنوز نیازمند بررسی است.
- Refresh: رویداد مشترک PreFactorChanges، تطبیق درجا، حفظ وضعیت آکاردئون، حذف پاسخ قدیمی و Skeleton فقط در دریافت foreground؛ هنوز پاسخ فهرست کامل از سرور دریافت می‌شود، نه delta SQL/HTML.
- CI روی آخرین commit کد 707550ff16122972ad7d2f87f14bf30cbf39080b، [run 47842538868](https://github.com/nikatimodern/VazinCrm/actions/runs/47842538868)، موفق بوده است. این موفقیت شامل Build/Razor، بررسی ساختار، Syntax JS و تست‌های CI است؛ نه ادعای اجرای SQL integration یا پذیرش مرورگر و کارایی. بازبینی تصویری کاربر انجام شده، اما پذیرش کامل همه سناریوها ثبت نشده است.
- بدون شروع مرحله بعد، Merge به main، اجرای Migration یا تغییر Grant. تنظیم مجوزها با کاربر؛ موارد موکول‌شده طبق نقشه راه خارج از محدوده باقی بمانند.
