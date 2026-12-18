import 'package:flutter/material.dart';
import 'accounting_page.dart';
import 'customers_page.dart';
import 'invoices_page.dart';
import 'parts_page.dart';
import 'repairs_page.dart';
import 'technicians_page.dart';

class HomePage extends StatefulWidget {
  const HomePage({super.key});

  @override
  State<HomePage> createState() => _HomePageState();
}

class _HomePageState extends State<HomePage> {
  int tab = 0;

  @override
  Widget build(BuildContext context) {
    final pages = <Widget>[
      const CustomersPage(),
      const TechniciansPage(),
      const PartsPage(),
      const RepairsPage(),
      const InvoicesPage(),
      const AccountingPage(),
    ];
    return Scaffold(
      appBar: AppBar(title: const Text('نظام محاسبة صيانة الهواتف')),
      body: Row(
        children: [
          NavigationRail(
            selectedIndex: tab,
            onDestinationSelected: (v) => setState(() => tab = v),
            labelType: NavigationRailLabelType.all,
            destinations: const [
              NavigationRailDestination(icon: Icon(Icons.people), label: Text('العملاء')),
              NavigationRailDestination(icon: Icon(Icons.engineering), label: Text('الفنيون')),
              NavigationRailDestination(icon: Icon(Icons.inventory), label: Text('قطع الغيار')),
              NavigationRailDestination(icon: Icon(Icons.build), label: Text('الصيانة')),
              NavigationRailDestination(icon: Icon(Icons.receipt_long), label: Text('الفواتير')),
              NavigationRailDestination(icon: Icon(Icons.account_balance), label: Text('المحاسبة')),
            ],
          ),
          const VerticalDivider(width: 1),
          Expanded(child: pages[tab]),
        ],
      ),
    );
  }
}
