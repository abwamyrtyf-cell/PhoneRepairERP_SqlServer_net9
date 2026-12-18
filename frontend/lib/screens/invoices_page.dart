import 'package:flutter/material.dart';
import '../services/api.dart';
import '../widgets/common.dart';

class InvoicesPage extends StatefulWidget {
  const InvoicesPage({super.key});

  @override
  State<InvoicesPage> createState() => _InvoicesPageState();
}

class _InvoicesPageState extends State<InvoicesPage> {
  late Future<List<dynamic>> data = Api.getList('invoices');

  void refresh() => setState(() => data = Api.getList('invoices'));

  Future<void> payDialog(Map<String, dynamic> inv) async {
    final amount = TextEditingController(text: money(inv['remaining']));
    String method = 'Cash';
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setS) => AlertDialog(
          title: Text('تحصيل الفاتورة ${inv['invoiceNo']}'),
          content: Column(mainAxisSize: MainAxisSize.min, children: [
            Text('المتبقي: ${money(inv['remaining'])}'),
            TextField(controller: amount, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: 'المبلغ')),
            DropdownButtonFormField<String>(
              value: method,
              items: const [
                DropdownMenuItem(value: 'Cash', child: Text('نقداً')),
                DropdownMenuItem(value: 'Transfer', child: Text('حوالة')),
                DropdownMenuItem(value: 'Card', child: Text('بطاقة')),
              ],
              onChanged: (v) => setS(() => method = v ?? 'Cash'),
            ),
          ]),
          actions: [
            TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text('إلغاء')),
            FilledButton(onPressed: () => Navigator.pop(ctx, true), child: const Text('تسجيل الدفعة')),
          ],
        ),
      ),
    );
    if (ok != true) return;
    final a = parseNum(amount.text);
    if (a == null || a <= 0) {
      if (mounted) showMessage(context, 'أدخل مبلغاً صحيحاً', error: true);
      return;
    }
    if (!mounted) return;
    final done = await guarded(
      context,
      () => Api.post('invoices/${inv['id']}/payments', {'amount': a, 'method': method}),
      success: 'تم تسجيل الدفعة',
    );
    if (done) refresh();
  }

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.all(20),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Row(children: [
            Expanded(child: pageTitle('الفواتير')),
            IconButton(onPressed: refresh, icon: const Icon(Icons.refresh), tooltip: 'تحديث'),
          ]),
          Expanded(
            child: FutureList(
              future: data,
              emptyText: 'لا توجد فواتير بعد. أصدر فاتورة من شاشة الصيانة لأمر بحالة «جاهز».',
              itemBuilder: (c, x) {
                final status = '${x['status']}';
                return Card(
                  child: ListTile(
                    title: Text('${x['invoiceNo']}  |  ${x['customerName']}'),
                    subtitle: Text(
                      'أمر: ${x['orderNo']}  |  الإجمالي: ${money(x['total'])}  |  المدفوع: ${money(x['paid'])}  |  '
                      'المتبقي: ${money(x['remaining'])}  |  ${invoiceStatusAr[status] ?? status}',
                    ),
                    trailing: status == 'Paid' ? const Icon(Icons.check_circle, color: Colors.green) : FilledButton(onPressed: () => payDialog(x), child: const Text('تحصيل')),
                  ),
                );
              },
            ),
          ),
        ],
      ),
    );
  }
}
