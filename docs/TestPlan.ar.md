# خطة تجربة يدوية — CourseHub

## لمتابعة الجداول

DECLARE @sql nvarchar(max) = N'';
SELECT @sql += N'SELECT ''' + s.name + N'.' + t.name + N''' AS [Table], * FROM '
             + QUOTENAME(s.name) + N'.' + QUOTENAME(t.name) + N';' + CHAR(13)
FROM sys.tables t
JOIN sys.schemas s ON s.schema_id = t.schema_id
WHERE t.is_ms_shipped = 0 AND t.name <> '__EFMigrationsHistory'
ORDER BY s.name, t.name;

PRINT @sql;               
EXEC sp_executesql @sql; 


## قبل البدء

- شغّل الـ API:
  ```powershell
  dotnet run --project src/Bootstrapper/CourseHub.Api --launch-profile http
  ```
- جرّب من Scalar على `http://localhost:5277/scalar`، أو من Postman، أو من ملف `.http`.
- **التوكن:** كل طلب يحتاج تسجيل دخول يرسل الهيدر `Authorization: Bearer <accessToken>`، والتوكن يأتي من `POST /users/login`.
- **انتظر 1–2 ثانية** بعد أي خطوة تطلق حدثًا (Event)، قبل أن تتحقق من نتيجتها في وحدة أخرى. الأحداث تنتقل في الخلفية: Outbox ثم Inbox، كل مرحلة تأخذ حوالي ثانية.
- **مسار كل حدث:**
  ```
  Domain event → OutboxInterceptor → <module>.OutboxMessages → OutboxProcessor → <module>.InboxMessages → InboxProcessor → Handler
  ```

### الـ Handlers في المشروع

| Handler | الوحدة التي تستقبل | الحدث | الملف |
|---|---|---|---|
| `EnrollmentCreatedHandler` | Billing | `EnrollmentCreated` | `src/Modules/Billing/CourseHub.Billing/IntegrationEventHandlers/EnrollmentCreatedHandler.cs` |
| `EnrollmentCancelledHandler` | Billing | `EnrollmentCancelled` | `src/Modules/Billing/CourseHub.Billing/IntegrationEventHandlers/EnrollmentCancelledHandler.cs` |
| `PaymentSucceededHandler` | Enrollment | `PaymentSucceeded` | `src/Modules/Enrollment/CourseHub.Enrollment/IntegrationEventHandlers/PaymentSucceededHandler.cs` |
| `PaymentFailedOrExpiredHandler` | Enrollment | `PaymentFailed` / `PaymentExpired` | `src/Modules/Enrollment/CourseHub.Enrollment/IntegrationEventHandlers/PaymentFailedOrExpiredHandler.cs` |
| `RefundCompletedHandler` | Enrollment | `RefundCompleted` | `src/Modules/Enrollment/CourseHub.Enrollment/IntegrationEventHandlers/RefundCompletedHandler.cs` |
| `CourseCapacityChangedHandler` | Enrollment | `CourseCapacityChanged` | `src/Modules/Enrollment/CourseHub.Enrollment/IntegrationEventHandlers/CourseCapacityChangedHandler.cs` |
| `EnrollmentConfirmedHandler` | Notifications | `EnrollmentConfirmed` | `src/Modules/Notifications/CourseHub.Notifications/IntegrationEventHandlers/EnrollmentConfirmedHandler.cs` |
| `EnrollmentCancelledHandler` | Notifications | `EnrollmentCancelled` | `src/Modules/Notifications/CourseHub.Notifications/IntegrationEventHandlers/EnrollmentCancelledHandler.cs` |

> **انتبه:** يوجد Handler اسمه `EnrollmentCancelledHandler` في **وحدتين**: Billing وNotifications. نفس الحدث `EnrollmentCancelled` يصل إلى الوحدتين، وكل وحدة تشغّل الـ Handler الخاص بها فقط.
> - **Billing:** يلغي الفاتورة إذا لم تُدفع.
> - **Notifications:** يرسل للطالب رسالة تشرح سبب الإلغاء، والسبب يأتي في الحقل `Reason` داخل الحدث (NTF-04).

> **نصيحة:** ضع Breakpoint داخل `HandleAsync` في كل Handler قبل أن تبدأ، لترى متى يُستدعى كل واحد.

---

## الجزء 0 — المدرّب (Admin) يضيف دورة

> لا يوجد دور Admin في النظام. المدرّب الأساسي (Seeded Instructor) هو الـ "Admin" (USR-04، USR-06).

### 0.1 تسجيل دخول المدرّب
`POST /users/login`
```json
{ "email": "instructor@coursehub.local", "password": "Instructor#2026" }
```
- **المتوقع:** `200`، والرد فيه `accessToken`. احفظه باسم **توكن المدرّب**.
- **Event Handler:** لا يوجد.

### 0.2 إضافة دورة
`POST /courses` باستخدام توكن المدرّب:
```json
{ "title": "Modular Monolith Course", "description": "Test plan", "price": 100, "capacity": 10 }
```
- **المتوقع:** `201`، والدورة تبدأ بحالة `Draft` (CRS-02). احفظ `id` باسم **courseId**.
- **Event Handler:** لا يوجد.

### 0.3 نشر الدورة (ضروري)
`POST /courses/{courseId}/publish` باستخدام توكن المدرّب.
- **المتوقع:** `204`.
- **لماذا هذه الخطوة؟** التسجيل لا يقبل إلا الدورات المنشورة (ENR-06). بدونها يرجع `409 Enrollment.CourseNotPublished`.
- **Event Handler:** لا يوجد.

> **ملاحظة:** السعة 10 حتى لا تمتلئ الدورة ولا تتدخل قائمة الانتظار في النتائج.

---

## الجزء 1 — الطالب 1: تسجيل ← دفع ← إشعار

### 1.1 إنشاء الحساب
`POST /users/register`
```json
{ "email": "student1@coursehub.local", "password": "Student#2026", "fullName": "Student One", "phoneNumber": "0591111111" }
```
- **المتوقع:** `201`. الحساب الجديد طالب تلقائيًا (USR-03).
- **Event Handler:** لا يوجد.

### 1.2 تسجيل الدخول
`POST /users/login` بنفس البريد وكلمة المرور.
- **المتوقع:** `200`. احفظ **توكن الطالب 1**.

### 1.3 التسجيل في الدورة
`POST /enrollments` باستخدام توكن الطالب 1:
```json
{ "courseId": "<courseId>" }
```
- **المتوقع:** `200`، والرد: `outcome = "Enrolled"` و`status = "Pending"`. احفظ **enrollmentId**.
- **الحدث:** `EnrollmentCreated`، من Enrollment إلى Billing.
- **⚙️ Event Handler:** **`EnrollmentCreatedHandler`** في وحدة Billing:
  - يسأل `ICoursesApi` عن سعر الدورة.
  - ينشئ فاتورة `Unpaid` بمبلغ 100، ومهلة دفعها 30 دقيقة (BIL-01، BIL-04).

### 1.4 عرض الفاتورة (بعد ثانيتين)
`GET /billing/invoices/mine` باستخدام توكن الطالب 1.
- **المتوقع:** فاتورة واحدة، `status = "Unpaid"` و`amount = 100`. احفظ **invoiceId**.

### 1.5 الدفع
`POST /billing/invoices/{invoiceId}/pay`
```json
{ "simulateFailure": false }
```
- **المتوقع:** `200`، والرد: `outcome = "Succeeded"` و`invoiceStatus = "Paid"`.
- **الحدث الأول:** `PaymentSucceeded`، من Billing إلى Enrollment.
  - **⚙️ Event Handler:** **`PaymentSucceededHandler`** في Enrollment. يستدعي `CourseSeats.Confirm`، فيصبح التسجيل `Confirmed` (BIL-06).
- **الحدث الثاني (يتولّد من الأول):** `EnrollmentConfirmed`، من Enrollment إلى Notifications.
  - **⚙️ Event Handler:** **`EnrollmentConfirmedHandler`** في Notifications:
    - يسأل `IUsersApi` عن بريد الطالب واسمه، و`ICoursesApi` عن اسم الدورة.
    - يرسل رسالة عبر `FakeMessageSender` ويحفظها في `MessageLog` (NTF-01…03).

### 1.6 التحقق من التسجيل (بعد ثانيتين)
`GET /enrollments/mine`
- **المتوقع:** التسجيل حالته `Confirmed`.

### 1.7 التحقق من الإشعارات (بعد ثانيتين)
`GET /notifications/mine`
- **المتوقع:** **رسالة واحدة**:
  - العنوان: `Your enrollment in "Modular Monolith Course" is confirmed`
  - `sentTo = student1@coursehub.local`

### ملخص الطالب 1
```
Enroll ──EnrollmentCreated──▶ EnrollmentCreatedHandler (Billing)            → invoice Unpaid
Pay    ──PaymentSucceeded───▶ PaymentSucceededHandler (Enrollment)          → enrollment Confirmed
       ──EnrollmentConfirmed▶ EnrollmentConfirmedHandler (Notifications)    → message logged
```

---

## الجزء 2 — الطالب 2: تسجيل ← إلغاء ← إشعار الإلغاء

### 2.1 إنشاء الحساب، ثم 2.2 تسجيل الدخول
مثل الطالب 1، بالبريد `student2@coursehub.local`. احفظ **توكن الطالب 2**.

### 2.3 التسجيل في الدورة
`POST /enrollments` بنفس الـ `courseId`.
- **المتوقع:** `Enrolled` و`Pending`. احفظ **enrollmentId**.
- **⚙️ Event Handler:** **`EnrollmentCreatedHandler`** في Billing، فتُنشأ فاتورة `Unpaid`.

### 2.4 التأكد من وجود الفاتورة (بعد ثانيتين)
`GET /billing/invoices/mine`
- **المتوقع:** فاتورة `Unpaid`. **لا تدفعها.**

### 2.5 الإلغاء
`POST /enrollments/{enrollmentId}/cancel` باستخدام توكن الطالب 2.
- **المتوقع:** `204`.
- **الحدث:** `EnrollmentCancelled` مع `Reason = "StudentCancelled"`، ويصل إلى **وحدتين**:
  - **⚙️ Event Handler 1:** **`EnrollmentCancelledHandler`** في Billing. الفاتورة غير مدفوعة، فتصبح `Cancelled` (BIL-10).
  - **⚙️ Event Handler 2:** **`EnrollmentCancelledHandler`** في Notifications. يرسل رسالة "تم الإلغاء بنجاح" (NTF-04).
- لو كانت قائمة الانتظار فيها طلاب، لأخذ أولهم المقعد وأُطلق `EnrollmentCreated` له. هنا القائمة فارغة.

### 2.6 التحقق (بعد ثانيتين)
- `GET /enrollments/mine` ← التسجيل `Cancelled`.
- `GET /billing/invoices/mine` ← الفاتورة `Cancelled`.
- محاولة دفعها `POST /billing/invoices/{invoiceId}/pay` ← `409 Billing.InvoiceClosed`.

### 2.7 التحقق من الإشعارات (بعد ثانيتين)
`GET /notifications/mine`
- **المتوقع:** **رسالة واحدة**:
  - `kind = "EnrollmentCancelled"`
  - العنوان: `Your enrollment in "Modular Monolith Course" is cancelled`
  - النص فيه: `was cancelled successfully`

### ملخص الطالب 2
```
Enroll ──EnrollmentCreated───▶ EnrollmentCreatedHandler (Billing)                → invoice Unpaid
Cancel ──EnrollmentCancelled─▶ EnrollmentCancelledHandler (Billing)              → invoice Cancelled
       (Reason=StudentCancelled) EnrollmentCancelledHandler (Notifications)      → "cancelled successfully"
```

---

## الجزء 3 — الطالب 3: تسجيل ← دفع ← استرداد ← إشعار

### 3.1 إنشاء الحساب، ثم 3.2 تسجيل الدخول
بالبريد `student3@coursehub.local`. احفظ **توكن الطالب 3**.

### 3.3 التسجيل في الدورة
`POST /enrollments`
- **⚙️ Event Handler:** **`EnrollmentCreatedHandler`** في Billing، فتُنشأ فاتورة `Unpaid`.

### 3.4 عرض الفاتورة (بعد ثانيتين)
`GET /billing/invoices/mine`. احفظ **invoiceId**.

### 3.5 الدفع
`POST /billing/invoices/{invoiceId}/pay` مع `{ "simulateFailure": false }`.
- **⚙️ Event Handler 1:** **`PaymentSucceededHandler`** في Enrollment، فيصبح التسجيل `Confirmed`.
- **⚙️ Event Handler 2:** **`EnrollmentConfirmedHandler`** في Notifications، فتُرسل رسالة التأكيد.

### 3.6 التحقق (بعد ثانيتين)
- `GET /enrollments/mine` ← `Confirmed`.
- `GET /notifications/mine` ← رسالة واحدة.

### 3.7 طلب الاسترداد
`POST /billing/invoices/{invoiceId}/refund`
- **المتوقع:** `204`، لأننا ما زلنا داخل مهلة الـ 14 يومًا (BIL-05).
- **الحدث الأول:** `RefundCompleted`، من Billing إلى Enrollment.
  - **⚙️ Event Handler:** **`RefundCompletedHandler`** في Enrollment. يستدعي `CourseSeats.CancelRefunded`، فيصبح التسجيل `Cancelled`. المقعد يذهب لأول طالب في قائمة الانتظار إن وُجد (BIL-09).
- **الحدث الثاني (يتولّد من الإلغاء):** `EnrollmentCancelled` مع `Reason = "Refunded"`، ويصل إلى وحدتين:
  - **⚙️ Event Handler:** **`EnrollmentCancelledHandler`** في Billing. **لا يغيّر شيئًا**، لأن الفاتورة أصبحت `Refunded` وليست `Unpaid`.
  - **⚙️ Event Handler:** **`EnrollmentCancelledHandler`** في Notifications. يرسل رسالة "تم الاسترداد بنجاح" (NTF-04).
- **رسالة واحدة فقط للاسترداد:** لا يوجد Handler في Notifications لـ `RefundCompleted`، والرسالة تأتي من `EnrollmentCancelled` بسبب `Refunded`.

### 3.8 التحقق (بعد ثانيتين)
- `GET /enrollments/mine` ← `Cancelled`.
- `GET /billing/invoices/{invoiceId}` ← `status = "Refunded"`، وفيه محاولة دفع ناجحة واحدة.
- طلب استرداد مرة ثانية ← `409 Billing.NotPaid`.

### 3.9 التحقق من الإشعارات (بعد ثانيتين)
`GET /notifications/mine`
- **المتوقع:** **رسالتان**، الأحدث أولًا:
  1. `kind = "EnrollmentCancelled"`، والعنوان `Your refund for "Modular Monolith Course" is complete`
  2. `kind = "EnrollmentConfirmed"`، وهي رسالة التأكيد من الخطوة 3.5

### ملخص الطالب 3
```
Enroll ──EnrollmentCreated───▶ EnrollmentCreatedHandler (Billing)          → invoice Unpaid
Pay    ──PaymentSucceeded────▶ PaymentSucceededHandler (Enrollment)        → enrollment Confirmed
       ──EnrollmentConfirmed─▶ EnrollmentConfirmedHandler (Notifications)  → message logged
Refund ──RefundCompleted─────▶ RefundCompletedHandler (Enrollment)         → enrollment Cancelled
       ──EnrollmentCancelled─▶ EnrollmentCancelledHandler (Billing)        → nothing (invoice already Refunded)
         (Reason=Refunded)     EnrollmentCancelledHandler (Notifications)  → "refund is complete"
```

---

## (اختياري) الجزء 3.5: فشل الدفع

جرّب هذا الجزء بطالب رابع:
1. سجّل الطالب في الدورة.
2. ادفع الفاتورة مع `{ "simulateFailure": true }`.

ما يحدث:
- `PaymentFailedOrExpiredHandler` في Enrollment يلغي التسجيل.
- `EnrollmentCancelledHandler` في Notifications يرسل رسالة: `Your payment was declined, so your enrollment ... was cancelled` (BIL-08، NTF-04).

إذا لم تدفع الفاتورة حتى تنتهي مهلتها، تكون الرسالة: `The time to pay ran out ...`. لتجربة ذلك بسرعة، شغّل الـ API بمهلة قصيرة: `$env:Billing__PaymentTimeout='00:00:30'`.

---

## الجزء 4 — تحقق نهائي من المدرّب

`GET /enrollments/courses/{courseId}/students` باستخدام توكن المدرّب.
- **المتوقع:** طالب واحد فقط، هو **الطالب 1** بحالة `Confirmed`، و`seatsTaken = 1`.
- الطالب 2 ألغى، والطالب 3 استرد، والقائمة تعرض التسجيلات النشطة فقط (ENR-07).

## (اختياري) رؤية الأحداث في قاعدة البيانات

```sql
SELECT Type, OccurredAt, ProcessedAt FROM enrollment.OutboxMessages    ORDER BY OccurredAt DESC;
SELECT Type, OccurredAt, ProcessedAt FROM billing.OutboxMessages       ORDER BY OccurredAt DESC;
SELECT Type, ProcessedAt, Attempts, Error FROM billing.InboxMessages       ORDER BY OccurredAt DESC;
SELECT Type, ProcessedAt, Attempts, Error FROM enrollment.InboxMessages    ORDER BY OccurredAt DESC;
SELECT Type, ProcessedAt, Attempts, Error FROM notifications.InboxMessages ORDER BY OccurredAt DESC;
SELECT Kind, RecipientEmail, Subject, SentAt FROM notifications.MessageLog ORDER BY SentAt DESC;
```

- **التوقع في كل الجداول:** `ProcessedAt` له قيمة، و`Error` فارغ.
- **عدد رسائل `MessageLog` الجديدة:** 4 بالضبط:
  - الطالب 1: رسالة تأكيد.
  - الطالب 2: رسالة إلغاء.
  - الطالب 3: رسالة تأكيد، ثم رسالة استرداد.
