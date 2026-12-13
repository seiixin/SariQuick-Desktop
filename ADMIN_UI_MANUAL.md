# SariQuick POS — Admin UI Manual

## 1. Layunin ng manual

Ang manual na ito ay gabay para sa administrator ng SariQuick POS. Sakop nito ang mga page na makikita sa Admin sidebar, ang gamit ng bawat pangunahing button, at ang karaniwang workflow sa pag-manage ng store.

> Paalala: Ang mga button at field na available ay maaaring magbago depende sa user role at sa kasalukuyang configuration ng application.

## 2. Pag-login at pangunahing navigation

1. Buksan ang SariQuick POS.
2. Mag-login gamit ang admin account.
3. Gamitin ang sidebar sa kaliwa para lumipat ng page.
4. Gamitin ang sidebar toggle sa top bar para paliitin o palawakin ang sidebar.
5. I-click ang notification bell para makita ang owner notifications. Maaaring i-refresh ang listahan at piliin ang **Mark all read**.
6. I-click ang **Logout** kapag tapos na ang session.

### Mga karaniwang UI control

- **Add / New** — gumawa ng bagong record.
- **Edit** — baguhin ang kasalukuyang record.
- **Delete** — magtanggal ng record pagkatapos ng confirmation.
- **Save** — i-save ang bagong data o mga pagbabago.
- **Cancel / Close** — isara ang form nang hindi sine-save ang pagbabago.
- **Refresh / Reload** — kunin muli ang pinakabagong data.
- Search at filter fields — paliitin ang listahan ayon sa keyword, date, status, o category.

## 3. Dashboard

### Gamit

Ang Dashboard ang mabilisang overview ng operasyon ng store. Ipinapakita nito ang sales, orders, active employees, low-stock items, sales chart, at recent orders.

### Mga pangunahing bahagi

- **Total Sales Today** — kabuuang sales sa kasalukuyang araw.
- **Total Sales This Year** — accumulated sales para sa taon.
- **Orders Today** — bilang ng orders ngayong araw.
- **Active Employees** — bilang ng active employee records.
- **Low Stock Items** — mga item na nasa low-stock level.
- **Sales chart** — piliin ang **Monthly** o **Yearly** para baguhin ang period ng graph.
- **Recent Orders** — mabilis na listahan ng mga bagong order.

### Paggamit

1. Buksan ang **Dashboard** mula sa sidebar.
2. Suriin ang KPI cards para sa mabilisang status ng store.
3. Piliin ang **Monthly** o **Yearly** sa sales chart kung kailangan ng trend view.
4. I-click ang **Refresh** para i-update ang displayed figures.
5. Gamitin ang dashboard shortcuts para direktang pumunta sa Sales Analytics, Inventory Analytics, o Rename Store.

## 5. Employees

### Gamit

Ang Employees page ay para sa employee profile at employment information na ginagamit din sa attendance at payroll.

### Workflow

1. Buksan ang **Employees**.
2. I-click ang **Add Employee**.
3. Punan ang required fields gaya ng pangalan, employee ID, position, at iba pang contact o employment details.
4. I-click ang **Save**.
5. Gamitin ang search/filter para hanapin ang employee.
6. I-click ang **Edit** para mag-update o **Delete** para magtanggal ng record.

### Paalala

Siguraduhing tama ang employee ID at position dahil ginagamit ang mga ito sa attendance, leave, at payroll records.

## 6. Positions

### Gamit

Dito ginagawa at ina-update ang mga job position na maaaring i-assign sa employees.

### Workflow

1. Pumunta sa **Positions**.
2. I-click ang **Add Position**.
3. Ilagay ang position name at iba pang required compensation o description fields.
4. I-click ang **Save**.
5. I-click ang **Edit** para baguhin ang position.
6. I-click ang **Delete** kung wala nang gumagamit ng position.

## 7. Permissions

### Gamit

Ang Permissions page ay para kontrolin kung aling modules o actions ang maaaring gamitin ng isang role.

### Workflow

1. Buksan ang **Permissions**.
2. Pumili ng role o permission group.
3. I-check o i-uncheck ang access sa kinakailangang modules/actions.
4. I-click ang **Save**.
5. Mag-log out at mag-log in muli sa affected account para masigurong na-apply ang bagong permissions.

### Best practice

Gamitin ang least-privilege approach: ibigay lamang ang access na kailangan para sa trabaho ng user.

## 8. Categories

### Gamit

Ang Categories page ay para sa product categories na ginagamit sa Inventory at reports.

### Workflow

1. Pumunta sa **Categories**.
2. I-click ang **+ Add Category**.
3. Ilagay ang category name.
4. I-click ang **Save**.
5. I-click ang **Edit** para palitan ang pangalan.
6. I-click ang **Delete** para magtanggal ng category.

### Paalala

Gumamit ng malinaw at hindi duplicate na category names. Kung may products pang naka-assign sa category, suriin muna ang epekto bago ito tanggalin.

## 9. Inventory

### Gamit

Dito minamanage ang products, barcode, quantity, category, cost, selling price, expiry date, stock movements, at stock analytics.

### Magdagdag o mag-edit ng item

1. Buksan ang **Inventory**.
2. I-click ang **+ Add Item** para gumawa ng bagong product.
3. Punan ang barcode, product name, category, quantity, cost, price, at expiry date kung kailangan.
4. I-click ang **Save**.
5. Para sa existing item, i-click ang row action na **Edit**.
6. Gamitin ang **Delete** kung kailangang alisin ang item.

### Import Excel/CSV

1. I-click ang **Import Excel/CSV**.
2. Basahin ang step-by-step guide sa popup.
3. I-click ang **Download Excel Format with Samples** para kumuha ng tamang template.
4. Punan ang template. Required ang **Barcode**, **Quantity**, **Cost**, at **Price**; optional ang Product Name at Category.
5. Bumalik sa popup at i-click ang **Import Now**.
6. Piliin ang `.xlsx` o `.csv` file.
7. Kung may conflict sa existing cost o price, piliin kung **Replace Existing Values**, **Keep Current Values**, o **Cancel**.
8. Suriin ang success message at i-refresh ang table kung kinakailangan.

### Iba pang inventory controls

- **Search** — hanapin ang barcode, product name, o category.
- **Stock History** — tingnan ang stock movement history.
- **Refresh** — i-reload ang inventory data.
- **Quick Scan / barcode actions** — gamitin para sa mabilis na stock-in o item lookup.
- **Expiry and low-stock cards** — gamitin bilang alert para sa replenishment at expiry review.

## 10. Sales & Reports

### Gamit

Ang Sales page ay para gumawa ng sales summary at mag-export ng report.

### Workflow

1. Pumunta sa **Sales**.
2. Piliin ang report period.
3. Piliin ang month kung kinakailangan.
4. I-click ang **Generate**.
5. Suriin ang sales totals at report table.
6. I-click ang **Export CSV** para i-save ang report.
7. Gamitin ang **Print Summary** kung kailangan ng printable copy.

## 11. Receipts

### Gamit

Dito hinahanap at nire-review ang mga sales receipt.

### Workflow

1. Buksan ang **Receipts**.
2. Gamitin ang search o filters para hanapin ang receipt number, customer, date, o status.
3. Piliin ang receipt sa table.
4. I-click ang view/details action para makita ang items, payment, at totals.
5. Gamitin ang print/export action kung available sa receipt view.

### Paalala

I-verify ang receipt number at payment details bago gumawa ng anumang correction o reversal.

## 12. Tables

### Gamit

Ang Tables page ay para sa dine-in table setup at status monitoring.

### Workflow

1. Pumunta sa **Tables**.
2. I-click ang **Add Table** para gumawa ng table.
3. Ilagay ang table number/name at capacity kung available.
4. I-click ang **Save**.
5. Gamitin ang edit action para baguhin ang table information.
6. Gamitin ang delete action para tanggalin ang table na hindi na ginagamit.
7. Suriin ang status ng table bago gamitin sa POS operations.

## 13. Attendance

### Gamit

Ang Attendance page ay para sa timekeeping, leave requests, approvals, at work schedules.

### Mag-log ng attendance

1. Buksan ang **Attendance**.
2. I-click ang **+ Log Attendance**.
3. Piliin ang employee at ilagay ang petsa, time-in/time-out, o status.
4. I-save ang record.
5. Gamitin ang employee/date filters para i-review ang entries.

### Mag-review ng leave request

1. Sa Attendance page, hanapin ang **Leave Requests** o **Pending Approvals**.
2. Piliin ang request para makita ang employee, leave dates, at reason.
3. I-approve o i-reject ang request ayon sa policy ng store.
4. I-refresh ang listahan at tiyaking nagbago ang status.

### Work Schedules

1. I-click ang **Work Schedules**.
2. I-click ang **+ Add Row** para magdagdag ng schedule.
3. Ilagay ang schedule label at i-check ang mga araw na pasok, gaya ng Mon–Fri o MWF.
4. I-click ang **Save**.
5. Gamitin ang **Edit** para baguhin at **Delete** para tanggalin ang schedule.
6. Gamitin ang **Reload** kung kailangang ibalik ang data mula sa database.

## 14. Payroll

### Gamit

Ang Payroll page ay para sa payroll periods, employee pay computation, deductions, at payroll records.

### Workflow

1. Buksan ang **Payroll**.
2. Piliin ang payroll period o cutoff.
3. I-check ang employee attendance at work schedule inputs.
4. Ilagay o i-review ang salary, allowances, deductions, at adjustments.
5. I-click ang **Calculate/Generate** kung available.
6. Suriin ang gross pay, deductions, at net pay.
7. I-click ang **Save** o **Finalize** ayon sa workflow ng page.
8. Gamitin ang payslip preview para i-review ang individual payslip.

### Paalala

I-review muna ang attendance, leave, at deduction data bago i-finalize ang payroll.

## 15. Payslip Requests

### Gamit

Dito nire-review ng admin ang payslip requests mula sa employees.

### Workflow

1. Pumunta sa **Payslip Requests**.
2. Gamitin ang status filter para makita ang pending requests.
3. Buksan ang request at i-check ang employee, payroll period, at dahilan.
4. I-click ang approve, deny, mark done, reopen, o delete action depende sa kinakailangang step.
5. I-refresh ang page para kumpirmahin ang bagong status.

## 16. Database

### Gamit

Ang Database page ay para sa backup, restore, at data export/maintenance functions ng system.

### Workflow

1. Buksan ang **Database**.
2. Basahin ang description ng bawat available database action.
3. Para sa backup, pumili ng destination at i-confirm ang operation.
4. Para sa restore, piliin lamang ang tamang backup file at i-confirm matapos i-check ang file name/date.
5. Gamitin ang export function kung kailangan ng CSV data para sa reporting o review.

### Babala

Ang restore o destructive database operation ay maaaring magpalit o mag-overwrite ng data. Gumawa muna ng bagong backup bago mag-restore.

## 17. Utang Ledger

### Gamit

Ang Utang Ledger ay para sa POS Credit transactions, customer balances, payments, at aging status.

### Pag-review ng balanse

1. Buksan ang **Utang Ledger**.
2. Suriin ang **Customer Utang Breakdown** para makita ang top customer balances.
3. I-click ang customer bar para i-filter ang receipts ng customer.
4. Suriin ang **Credit Health & Aging Pulse** para sa current unpaid, partial payment, at overdue balances.

### Pag-record ng bayad

1. Hanapin ang receipt sa ledger.
2. I-click ang **Receipt** para tingnan ang detalye.
3. I-click ang **Payment**.
4. Ilagay ang payment amount at iba pang required details.
5. I-save at tiyaking nag-update ang Paid, Balance, at Status columns.

## 18. Recommended daily admin routine

1. Sa **Dashboard**, i-check ang sales, orders, low stock, at alerts.
2. Sa **Inventory**, tingnan ang low-stock at expiring items.
3. Sa **Attendance**, i-review ang pending leave approvals at incomplete attendance.
4. Sa **Utang Ledger**, tingnan ang overdue customer balances.
5. Sa **Sales** at **Receipts**, i-review ang daily totals at unusual transactions.
6. Sa **Payroll**, tiyaking tama ang inputs bago ang cutoff/finalization.
7. Gumawa ng regular **Database backup**.

## 19. Basic troubleshooting

### Hindi lumalabas ang bagong data

- I-click ang **Refresh** o **Reload**.
- I-check ang active filters at date range.
- Tiyaking na-click ang **Save**.

### Hindi ma-save ang record

- Punan ang lahat ng required fields.
- I-check kung duplicate ang barcode, username, employee ID, o category name.
- I-check ang format ng numeric fields gaya ng quantity, cost, at price.

### Hindi mabuksan ang imported Excel/CSV

- Gamitin ang template mula sa **Download Excel Format with Samples**.
- Tiyaking `.xlsx` o `.csv` ang file.
- Tiyaking may Barcode, Quantity, Cost, at Price columns.
- Alisin ang duplicate barcode rows.

### Hindi makita ang page o action

- Maaaring walang permission ang kasalukuyang account.
- Mag-login gamit ang tamang role o ipasuri sa admin ang Permissions page.

### May maling value sa report

- I-refresh ang source page.
- I-check ang date/month/period filter.
- I-verify ang underlying receipts, inventory, attendance, o payroll records bago gumawa ng correction.

