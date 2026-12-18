import 'package:flutter/material.dart';
import '../services/api.dart';
import '../widgets/common.dart';

class TechniciansPage extends StatefulWidget {
  const TechniciansPage({super.key});

  @override
  State<TechniciansPage> createState() => _TechniciansPageState();
}

class _TechniciansPageState extends State<TechniciansPage> {
  final name = TextEditingController();
  final phone = TextEditingController();
  final commission = TextEditingController(text: '0');
  late Future<List<dynamic>> data = Api.getList('technicians');

  @override
  void dispose() {
    name.dispose();
    phone.dispose();
    commission.dispose();
    super.dispose();
  }

  Future<void> add() async {
    if (name.text.trim().isEmpty) {
      showMessage(context, 'اسم الفني مطلوب', error: true);
      return;
    }
    final pct = parseNum(commission.text);
    if (pct == null || pct < 0 || pct > 100) {
      showMessage(context, 'نسبة العمولة يجب أن تكون بين 0 و 100', error: true);
      return;
    }
    final ok = await guarded(
      context,
      () => Api.post('technicians', {'name': name.text.trim(), 'phone': phone.text.trim(), 'commissionPercent': pct}),
      success: 'تمت إضافة الفني',
    );
    if (ok) {
      name.clear();
      phone.clear();
      commission.text = '0';
      setState(() => data = Api.getList('technicians'));
    }
  }

  Future<void> showCommission(Map<String, dynamic> t) async {
    try {
      final r = await Api.getMap('technicians/${t['id']}/commissions');
      if (!mounted) return;
      final count = (r['orders'] as List).length;
      await showDialog<void>(
        context: context,
        builder: (ctx) => AlertDialog(
          title: Text('عمولة ${t['name']}'),
          content: Text('عدد الأوامر المسلَّمة: $count\nإجمالي العمولة المستحقة: ${money(r['totalCommission'])}'),
          actions: [TextButton(onPressed: () => Navigator.pop(ctx), child: const Text('إغلاق'))],
        ),
      );
    } catch (e) {
      showMessage(context, e.toString(), error: true);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.all(20),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          pageTitle('الفنيون'),
          Row(children: [
            Expanded(child: TextField(controller: name, decoration: const InputDecoration(labelText: 'اسم الفني'))),
            const SizedBox(width: 8),
            Expanded(child: TextField(controller: phone, decoration: const InputDecoration(labelText: 'رقم الهاتف'))),
            const SizedBox(width: 8),
            SizedBox(
              width: 120,
              child: TextField(
                controller: commission,
                keyboardType: TextInputType.number,
                decoration: const InputDecoration(labelText: 'العمولة %'),
              ),
            ),
            const SizedBox(width: 8),
            FilledButton(onPressed: add, child: const Text('إضافة')),
          ]),
          const SizedBox(height: 12),
          Expanded(
            child: FutureList(
              future: data,
              itemBuilder: (c, x) => ListTile(
                leading: CircleAvatar(child: Text('${x['id']}')),
                title: Text('${x['name'] ?? ''}'),
                subtitle: Text('${x['phone'] ?? ''}  |  العمولة: ${x['commissionPercent']}%'),
                trailing: TextButton(onPressed: () => showCommission(x), child: const Text('العمولة المستحقة')),
              ),
            ),
          ),
        ],
      ),
    );
  }
}
