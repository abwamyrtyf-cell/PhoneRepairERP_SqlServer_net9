import 'package:flutter/material.dart';
import '../services/api.dart';
import '../widgets/common.dart';

class PartsPage extends StatefulWidget {
  const PartsPage({super.key});

  @override
  State<PartsPage> createState() => _PartsPageState();
}

class _PartsPageState extends State<PartsPage> {
  final name = TextEditingController();
  final cost = TextEditingController();
  final price = TextEditingController();
  final qty = TextEditingController();
  late Future<List<dynamic>> data = Api.getList('parts');

  @override
  void dispose() {
    name.dispose();
    cost.dispose();
    price.dispose();
    qty.dispose();
    super.dispose();
  }

  void refresh() => setState(() => data = Api.getList('parts'));

  Future<void> add() async {
    if (name.text.trim().isEmpty) {
      showMessage(context, 'اسم القطعة مطلوب', error: true);
      return;
    }
    final c = parseNum(cost.text) ?? 0;
    final p = parseNum(price.text) ?? 0;
    final q = parseNum(qty.text) ?? 0;
    if (c < 0 || p < 0 || q < 0) {
      showMessage(context, 'القيم لا يمكن أن تكون سالبة', error: true);
      return;
    }
    final ok = await guarded(
      context,
      () => Api.post('parts', {'name': name.text.trim(), 'purchaseCost': c, 'salePrice': p, 'quantity': q}),
      success: 'تمت إضافة القطعة (الكمية تُسجَّل رصيداً افتتاحياً)',
    );
    if (ok) {
      name.clear();
      cost.clear();
      price.clear();
      qty.clear();
      refresh();
    }
  }

  Future<void> purchaseDialog(Map<String, dynamic> part) async {
    final q = TextEditingController();
    final c = TextEditingController(text: money(part['purchaseCost']));
    String method = 'Cash';
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setS) => AlertDialog(
          title: Text('توريد: ${part['name']}'),
          content: Column(mainAxisSize: MainAxisSize.min, children: [
            TextField(controller: q, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: 'الكمية')),
            TextField(controller: c, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: 'تكلفة الوحدة')),
            DropdownButtonFormField<String>(
              value: method,
              items: const [
                DropdownMenuItem(value: 'Cash', child: Text('نقداً من الصندوق')),
                DropdownMenuItem(value: 'Credit', child: Text('آجل (ذمم الموردين)')),
              ],
              onChanged: (v) => setS(() => method = v ?? 'Cash'),
            ),
          ]),
          actions: [
            TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text('إلغاء')),
            FilledButton(onPressed: () => Navigator.pop(ctx, true), child: const Text('تسجيل')),
          ],
        ),
      ),
    );
    if (ok != true) return;
    final qv = parseNum(q.text);
    final cv = parseNum(c.text);
    if (qv == null || qv <= 0 || cv == null || cv < 0) {
      if (mounted) showMessage(context, 'أدخل كمية صحيحة وتكلفة صحيحة', error: true);
      return;
    }
    if (!mounted) return;
    final done = await guarded(
      context,
      () => Api.post('parts/${part['id']}/purchase', {'quantity': qv, 'unitCost': cv, 'paymentMethod': method}),
      success: 'تم تسجيل التوريد',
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
          pageTitle('قطع الغيار'),
          Wrap(spacing: 8, runSpacing: 8, crossAxisAlignment: WrapCrossAlignment.center, children: [
            SizedBox(width: 180, child: TextField(controller: name, decoration: const InputDecoration(labelText: 'اسم القطعة'))),
            SizedBox(width: 110, child: TextField(controller: cost, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: 'سعر الشراء'))),
            SizedBox(width: 110, child: TextField(controller: price, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: 'سعر البيع'))),
            SizedBox(width: 120, child: TextField(controller: qty, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: 'رصيد افتتاحي'))),
            FilledButton(onPressed: add, child: const Text('إضافة')),
          ]),
          const SizedBox(height: 12),
          Expanded(
            child: FutureList(
              future: data,
              itemBuilder: (c, x) => ListTile(
                leading: Icon(x['lowStock'] == true ? Icons.warning_amber : Icons.settings_input_component,
                    color: x['lowStock'] == true ? Colors.orange : null),
                title: Text('${x['name'] ?? ''}'),
                subtitle: Text('المتوفر: ${x['quantity']}  |  شراء: ${money(x['purchaseCost'])}  |  بيع: ${money(x['salePrice'])}'),
                trailing: TextButton(onPressed: () => purchaseDialog(x), child: const Text('توريد')),
              ),
            ),
          ),
        ],
      ),
    );
  }
}
