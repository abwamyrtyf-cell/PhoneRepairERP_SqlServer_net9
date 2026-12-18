import 'package:flutter/material.dart';
import '../services/api.dart';
import '../widgets/common.dart';

class CustomersPage extends StatefulWidget {
  const CustomersPage({super.key});

  @override
  State<CustomersPage> createState() => _CustomersPageState();
}

class _CustomersPageState extends State<CustomersPage> {
  final name = TextEditingController();
  final phone = TextEditingController();
  late Future<List<dynamic>> data = Api.getList('customers');

  @override
  void dispose() {
    name.dispose();
    phone.dispose();
    super.dispose();
  }

  Future<void> add() async {
    if (name.text.trim().isEmpty) {
      showMessage(context, 'اسم العميل مطلوب', error: true);
      return;
    }
    final ok = await guarded(
      context,
      () => Api.post('customers', {'name': name.text.trim(), 'phone': phone.text.trim()}),
      success: 'تمت إضافة العميل',
    );
    if (ok) {
      name.clear();
      phone.clear();
      setState(() => data = Api.getList('customers'));
    }
  }

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.all(20),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          pageTitle('إدارة العملاء'),
          Row(children: [
            Expanded(child: TextField(controller: name, decoration: const InputDecoration(labelText: 'اسم العميل'))),
            const SizedBox(width: 8),
            Expanded(child: TextField(controller: phone, decoration: const InputDecoration(labelText: 'رقم الهاتف'))),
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
                subtitle: Text('${x['phone'] ?? ''}'),
              ),
            ),
          ),
        ],
      ),
    );
  }
}
