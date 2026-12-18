import 'package:flutter/material.dart';
import '../services/api.dart';
import '../widgets/common.dart';

class AccountingPage extends StatefulWidget {
  const AccountingPage({super.key});

  @override
  State<AccountingPage> createState() => _AccountingPageState();
}

class _AccountingPageState extends State<AccountingPage> {
  final desc = TextEditingController();
  final amount = TextEditingController();
  late Future<Map<String, dynamic>> data = Api.getMap('accounting/trial-balance');

  @override
  void dispose() {
    desc.dispose();
    amount.dispose();
    super.dispose();
  }

  void refresh() => setState(() => data = Api.getMap('accounting/trial-balance'));

  Future<void> addExpense() async {
    final a = parseNum(amount.text);
    if (desc.text.trim().isEmpty || a == null || a <= 0) {
      showMessage(context, 'أدخل وصف المصروف ومبلغاً أكبر من صفر', error: true);
      return;
    }
    final ok = await guarded(
      context,
      () => Api.post('expenses', {'description': desc.text.trim(), 'amount': a, 'paymentMethod': 'Cash'}),
      success: 'تم تسجيل المصروف من الصندوق',
    );
    if (ok) {
      desc.clear();
      amount.clear();
      refresh();
    }
  }

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.all(20),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Row(children: [
            Expanded(child: pageTitle('المحاسبة')),
            IconButton(onPressed: refresh, icon: const Icon(Icons.refresh), tooltip: 'تحديث'),
          ]),
          Row(children: [
            Expanded(child: TextField(controller: desc, decoration: const InputDecoration(labelText: 'مصروف تشغيلي (وصف)'))),
            const SizedBox(width: 8),
            SizedBox(width: 140, child: TextField(controller: amount, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: 'المبلغ'))),
            const SizedBox(width: 8),
            FilledButton(onPressed: addExpense, child: const Text('تسجيل مصروف')),
          ]),
          const SizedBox(height: 12),
          Expanded(
            child: FutureBuilder<Map<String, dynamic>>(
              future: data,
              builder: (context, snap) {
                if (snap.hasError) return Center(child: Text('خطأ: ${snap.error}', style: const TextStyle(color: Colors.red)));
                if (!snap.hasData) return const Center(child: CircularProgressIndicator());
                final d = snap.data!;
                final rows = (d['accounts'] as List).cast<Map<String, dynamic>>();
                final balanced = d['isBalanced'] == true;
                return SingleChildScrollView(
                  child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                    DataTable(
                      columns: const [
                        DataColumn(label: Text('الرمز')),
                        DataColumn(label: Text('الحساب')),
                        DataColumn(label: Text('مدين'), numeric: true),
                        DataColumn(label: Text('دائن'), numeric: true),
                      ],
                      rows: [
                        for (final r in rows)
                          DataRow(cells: [
                            DataCell(Text('${r['code']}')),
                            DataCell(Text('${r['name']}')),
                            DataCell(Text(money(r['debit']))),
                            DataCell(Text(money(r['credit']))),
                          ]),
                        DataRow(cells: [
                          const DataCell(Text('')),
                          const DataCell(Text('الإجمالي', style: TextStyle(fontWeight: FontWeight.bold))),
                          DataCell(Text(money(d['totalDebit']), style: const TextStyle(fontWeight: FontWeight.bold))),
                          DataCell(Text(money(d['totalCredit']), style: const TextStyle(fontWeight: FontWeight.bold))),
                        ]),
                      ],
                    ),
                    const SizedBox(height: 8),
                    Text(
                      balanced ? 'ميزان المراجعة متوازن ✓' : 'تنبيه: ميزان المراجعة غير متوازن!',
                      style: TextStyle(color: balanced ? Colors.green : Colors.red, fontWeight: FontWeight.bold),
                    ),
                  ]),
                );
              },
            ),
          ),
        ],
      ),
    );
  }
}
