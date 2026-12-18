import 'dart:convert';
import 'package:http/http.dart' as http;

class ApiException implements Exception {
  ApiException(this.message);
  final String message;
  @override
  String toString() => message;
}

class Api {
  static const String base = 'http://localhost:5080/api';
  // يجب أن يطابق ApiKey في appsettings.json
  static const String apiKey = 'phone-repair-local-key';

  static const Map<String, String> _headers = {
    'Content-Type': 'application/json; charset=utf-8',
    'X-Api-Key': apiKey,
  };

  static Future<http.Response> _send(Future<http.Response> Function() call) async {
    try {
      return await call();
    } on Exception {
      throw ApiException('تعذر الاتصال بالخادم. تأكد من تشغيل الـ Backend على المنفذ 5080');
    }
  }

  static String _errorText(http.Response r) {
    final text = utf8.decode(r.bodyBytes).trim();
    if (text.isEmpty) return 'خطأ ${r.statusCode}';
    try {
      final d = jsonDecode(text);
      if (d is String) return d;
      if (d is Map && d['errors'] is Map) {
        final msgs = (d['errors'] as Map).values.expand((v) => v is List ? v : [v]).join('\n');
        if (msgs.isNotEmpty) return msgs;
      }
      if (d is Map && d['title'] is String) return d['title'] as String;
    } catch (_) {
      // ليس JSON: نعرض النص كما هو
    }
    return text;
  }

  static dynamic _decode(http.Response r) {
    if (r.statusCode < 200 || r.statusCode >= 300) throw ApiException(_errorText(r));
    if (r.bodyBytes.isEmpty) return null;
    return jsonDecode(utf8.decode(r.bodyBytes));
  }

  static Future<List<dynamic>> getList(String path) async {
    final r = await _send(() => http.get(Uri.parse('$base/$path'), headers: _headers));
    return _decode(r) as List<dynamic>;
  }

  static Future> getMap(String path) async {
    final r = await _send(() => http.get(Uri.parse('$base/$path'), headers: _headers));
    return _decode(r) as Map<String, dynamic>;
  }

  static Future<dynamic> post(String path, [Map<String, dynamic> data = const {}]) async {
    final r = await _send(() => http.post(Uri.parse('$base/$path'), headers: _headers, body: jsonEncode(data)));
    return _decode(r);
  }

  static Future<dynamic> put(String path, Map<String, dynamic> data) async {
    final r = await _send(() => http.put(Uri.parse('$base/$path'), headers: _headers, body: jsonEncode(data)));
    return _decode(r);
  }
}
