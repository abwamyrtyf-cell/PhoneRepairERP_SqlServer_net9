import 'package:flutter/material.dart';

const Map<String, String> statusAr = {
  'Received': 'مستلم',
  'Diagnosed': 'تم التشخيص',
  'WaitingApproval': 'بانتظار الموافقة',
  'InProgress': 'قيد الإصلاح',
  'Ready': 'جاهز',
  'Delivered': 'تم التسليم',
  'Cancelled': 'ملغي',
};

const Map<String, String> invoiceStatusAr = {
  'Unpaid': 'غير مدفوعة',
  'Partial': 'مدفوعة جزئياً',
  'Paid': 'مدفوعة',
};

void showMessage(BuildContext context, String text, {bool error = false}) {
  if (!context.mounted) return;
  ScaffoldMessenger.of(context).showSnackBar(SnackBar(
    content: Text(text),
    backgroundColor: error ? Colors.red.shade700 : null,
  ));
}

/// ينفّذ عملية ويعرض رسالة مفهومة عند الفشل بدل أن ينهار التطبيق. يرجع true عند النجاح.
Future<bool> guarded(BuildContext context, Future<void> Function() action, {String? success}) async {
  try {
    await action();
    if (success != null) showMessage(context, success);
    return true;
  } catch (e) {
    showMessage(context, e.toString(), error: true);
    return false;
  }
}

String money(dynamic v) {
  if (v == null) return '0.00';
  if (v is num) return v.toStringAsFixed(2);
  return v.toString();
}

/// يقبل الأرقام العربية (٠-٩) والفاصلة العشرية العربية.
double? parseNum(String s) {
  const arabic = '٠١٢٣٤٥٦٧٨٩';
  var t = s.trim().replaceAll('٫', '.').replaceAll(',', '.');
  for (var i = 0; i < 10; i++) {
    t = t.replaceAll(arabic[i], '$i');
  }
  return double.tryParse(t);
}

Widget pageTitle(String text) => Padding(
      padding: const EdgeInsets.only(bottom: 12),
      child: Text(text, style: const TextStyle(fontSize: 24, fontWeight: FontWeight.bold)),
    );

class FutureList extends StatelessWidget {
  const FutureList({
    super.key,
    required this.future,
    required this.itemBuilder,
    this.emptyText = 'لا توجد بيانات بعد',
  });

  final Future<List<dynamic>> future;
  final Widget Function(BuildContext context, Map<String, dynamic> item) itemBuilder;
  final String emptyText;

  @override
  Widget build(BuildContext context) {
    return FutureBuilder<List<dynamic>>(
      future: future,
      builder: (context, snap) {
        if (snap.hasError) {
          return Center(child: Text('خطأ: ${snap.error}', style: const TextStyle(color: Colors.red)));
        }
        if (!snap.hasData) return const Center(child: CircularProgressIndicator());
        final items = snap.data!;
        if (items.isEmpty) return Center(child: Text(emptyText));
        return ListView.builder(
          itemCount: items.length,
          itemBuilder: (c, i) => itemBuilder(c, items[i] as Map<String, dynamic>),
        );
      },
    );
  }
}
