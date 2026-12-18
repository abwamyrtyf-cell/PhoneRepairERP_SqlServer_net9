import 'package:flutter/material.dart';
import 'screens/home_page.dart';

void main() => runApp(const RepairApp());

class RepairApp extends StatelessWidget {
  const RepairApp({super.key});

  @override
  Widget build(BuildContext context) => MaterialApp(
        title: 'محاسبة صيانة الهواتف',
        debugShowCheckedModeBanner: false,
        theme: ThemeData(useMaterial3: true, colorSchemeSeed: const Color(0xFF176B87)),
        // الاتجاه من اليمين لليسار لكل التطبيق بما فيه النوافذ المنبثقة
        builder: (context, child) => Directionality(textDirection: TextDirection.rtl, child: child!),
        home: const HomePage(),
      );
}
