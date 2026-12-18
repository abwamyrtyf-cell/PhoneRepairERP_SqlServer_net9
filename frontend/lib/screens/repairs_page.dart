import 'package:flutter/material.dart';
import '../services/api.dart';
import '../widgets/common.dart';

class RepairsPage extends StatefulWidget {
  const RepairsPage({super.key});

  @override
  State<RepairsPage> createState() => _RepairsPageState();
}

class _RepairsPageState extends State<RepairsPage> {
  List<dynamic> repairs = [];
  List<dynamic> customers = [];
  List<dynamic> technicians = [];
  List<dynamic> parts = [];
  String? error;
  bool loading = true;

  int? customerId;
  int? technicianId;
  final brand = TextEditingController();
  final model = TextEditingController();
  final problem = TextEditingController();
  final labor = TextEditingController();
  final discount = TextEditingController();

  @override
  void initState() {
    super.initState();
    reload();
  }

  @override
  void dispose() {
    brand.dispose();
    model.dispose();
    problem.dispose();
    labor.dispose();
    discount.dispose();
    super.dispose();
  }

  Future<void> reload() async {
    try {
      final results = await Future.wait([
        Api.getList('repairs'),
        Api.getList('customers'),
        Api.getList('technicians'),
        Api.getList('parts'),
      ]);
      if (!mounted) return;
      setState(() {
        repairs = results[0];
        customers = results[1];
        technicians = results[2];
        parts = results[3];
        error = null;
        loading = false;
      });
    } catch (e) {
      if (!mounted) return;
      setState(() {
        error = e.toString();
        loading = false;
      });
    }
  }

  Future<void> add() async {
    final cid = customerId;
    if (cid == null) {
      showMessage(context, 'اختر العميل أولاً', error: true);
      return;
    }
    if (brand.text.trim().isEmpty || model.text.trim().isEmpty || problem.text.trim().isEmpty) {
      showMessage(context, 'أكمل الشركة والموديل والعطل', error: true);
      return;
    }
    final l = parseNum(labor.text) ?? 0;
    final d = parseNum(discount.text) ?? 0;
    if (l < 0 || d < 0) {
      showMessage(context, 'الأجرة والخصم لا يمكن أن يكونا سالبين', error: true);
      return;
    }
    final ok = await guarded(
      context,
      () => Api.post('repairs', {
        'customerId': cid,
        'technicianId': technicianId,
        'deviceBrand': brand.text.trim(),
        'deviceModel': model.text.trim(),
        'problem': problem.text.trim(),
        'laborAmount': l,
        'discount': d,
      }),
      success: 'تم فتح أمر الصيانة',
    );
    if (ok) {
      brand.clear();
      model.clear();
      problem.clear();
      labor.clear();
      discount.clear();
      await reload();
    }
  }

  Future<void> onAction(Map<String, dynamic> o, String v) async {
    if (v.startsWith('status:')) {
      final s = v.substring(7);
      final ok = await guarded(context, () => Api.put('repairs/${o['id']}/status', {'status': s}), success: 'تم تغيير الحالة');
      if (ok) await reload();
    } else if (v == 'part') {
      await addPartDialog(o);
    } else if (v == 'invoice') {
      final ok = await guarded(context, () => Api.post('invoices/from-repair/${o['id']}'), success: 'تم إصدار الفاتورة');
      if (ok) await reload();
    }
  }

  Future<void> addPartDialog(Map<String, dynamic> order) async {
    int? partId;
    final qty = TextEditingController(text: '1');
    final available = parts.where((p) => (p['quantity'] as num) > 0 && p['isActive'] == true).toList();
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setS) => AlertDialog(
          title: Text('إضافة قطعة إلى ${order['orderNo']}'),
          content: Column(mainAxisSize: MainAxisSize.min, children: [
            DropdownButtonFormField<int>(
              value: partId,
              hint: const Text('اختر القطعة'),
              isExpanded: true,
              items: [
                for (final p in available)
                  DropdownMenuItem<int>(value: p['id'] as int, child: Text('${p['name']} (المتوفر: ${p['quantity']})')),
              ],
              onChanged: (v) => setS(() => partId = v),
            ),
            TextField(controller: qty, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: 'الكمية')),
          ]),
          actions: [
            TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text('إلغاء')),
            FilledButton(onPressed: () => Navigator.pop(ctx, true), child: const Text('إضافة')),
          ],
        ),
      ),
    );
    final pid = partId;
    final q = parseNum(qty.text);
    if (ok != true) return;
    if (pid == null || q == null || q <= 0) {
      if (mounted) showMessage(context, 'اختر قطعة وأدخل كمية صحيحة', error: true);
      return;
    }
    if (!mounted) return;
    final done = await guarded(
      context,
      () => Api.post('repairs/${order['id']}/parts', {'partId': pid, 'quantity': q}),
      success: 'تم صرف القطعة للأمر',
    );
    if (done) await reload();
  }

  @override
  Widget build(BuildContext context) {
    if (loading) return const Center(child: CircularProgressIndicator());
    if (error != null) {
      return Center(
        child: Column(mainAxisSize: MainAxisSize.min, children: [
          Text('خطأ: $error', style: const TextStyle(color: Colors.red)),
          const SizedBox(height: 8),
          FilledButton(onPressed: reload, child: const Text('إعادة المحاولة')),
        ]),
      );
    }
    return Padding(
      padding: const EdgeInsets.all(20),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          pageTitle('أوامر الصيانة'),
          Wrap(spacing: 8, runSpacing: 8, crossAxisAlignment: WrapCrossAlignment.center, children: [
            SizedBox(
              width: 200,
              child: DropdownButtonFormField<int>(
                value: customerId,
                isExpanded: true,
                hint: const Text('العميل'),
                items: [for (final c in customers) DropdownMenuItem<int>(value: c['id'] as int, child: Text('${c['name']}'))],
                onChanged: (v) => setState(() => customerId = v),
              ),
            ),
            SizedBox(
              width: 180,
              child: DropdownButtonFormField<int?>(
                value: technicianId,
                isExpanded: true,
                hint: const Text('الفني (اختياري)'),
                items: [
                  const DropdownMenuItem<int?>(value: null, child: Text('بدون فني')),
                  for (final t in technicians) DropdownMenuItem<int?>(value: t['id'] as int, child: Text('${t['name']}')),
                ],
                onChanged: (v) => setState(() => technicianId = v),
              ),
            ),
            SizedBox(width: 120, child: TextField(controller: brand, decoration: const InputDecoration(labelText: 'الشركة'))),
            SizedBox(width: 140, child: TextField(controller: model, decoration: const InputDecoration(labelText: 'الموديل'))),
            SizedBox(width: 120, child: TextField(controller: labor, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: 'أجرة الصيانة'))),
            SizedBox(width: 100, child: TextField(controller: discount, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: 'الخصم'))),
            SizedBox(width: 220, child: TextField(controller: problem, decoration: const InputDecoration(labelText: 'العطل'))),
            FilledButton(onPressed: add, child: const Text('فتح أمر صيانة')),
          ]),
          const SizedBox(height: 12),
          Expanded(
            child: repairs.isEmpty
                ? const Center(child: Text('لا توجد أوامر صيانة بعد'))
                : ListView.builder(
                    itemCount: repairs.length,
                    itemBuilder: (c, i) {
                      final o = repairs[i] as Map<String, dynamic>;
                      final status = '${o['status']}';
                      final closed = status == 'Delivered' || status == 'Cancelled';
                      final hasInvoice = o['invoiceId'] != null;
                      return Card(
                        child: ListTile(
                          title: Text('${o['orderNo']} - ${o['deviceBrand']} ${o['deviceModel']}'),
                          subtitle: Text(
                            'العميل: ${o['customerName']}  |  الفني: ${o['technicianName'] ?? '—'}\n'
                            '${o['problem']}  |  الحالة: ${statusAr[status] ?? status}  |  أجرة: ${money(o['laborAmount'])}'
                            '${hasInvoice ? '  |  فاتورة #${o['invoiceId']}' : ''}',
                          ),
                          isThreeLine: true,
                          trailing: closed
                              ? null
                              : PopupMenuButton<String>(
                                  onSelected: (v) => onAction(o, v),
                                  itemBuilder: (c) => [
                                    for (final s in statusAr.keys)
                                      if (s != status) PopupMenuItem<String>(value: 'status:$s', child: Text('تغيير الحالة إلى: ${statusAr[s]}')),
                                    if (!hasInvoice) const PopupMenuItem<String>(value: 'part', child: Text('إضافة قطعة غيار')),
                                    if (status == 'Ready' && !hasInvoice) const PopupMenuItem<String>(value: 'invoice', child: Text('إصدار فاتورة')),
                                  ],
                                ),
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
