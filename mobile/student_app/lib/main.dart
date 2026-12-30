// ignore_for_file: deprecated_member_use

import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:http/http.dart' as http;

import 'account_deletion_page.dart';
import 'auth_session.dart';
import 'catalog_page.dart';

const apiBaseUrl = String.fromEnvironment(
  'EDUPLATFORM_API_URL',
  defaultValue: 'https://localhost:5001',
);

void main() => runApp(const EduPlatformStudentApp());

Future<bool> _defaultHasSession() => StudentAuthSession.instance.hasSession();

class EduPlatformStudentApp extends StatelessWidget {
  const EduPlatformStudentApp({super.key});

  @override
  Widget build(BuildContext context) => MaterialApp(
        title: 'EduPlatform',
        debugShowCheckedModeBanner: false,
        locale: const Locale('fa', 'IR'),
        supportedLocales: const [Locale('fa', 'IR'), Locale('en', 'US')],
        localizationsDelegates: const [
          GlobalMaterialLocalizations.delegate,
          GlobalWidgetsLocalizations.delegate,
          GlobalCupertinoLocalizations.delegate,
        ],
        theme: ThemeData(
          colorScheme: ColorScheme.fromSeed(
            seedColor: const Color(0xFF3157A4),
          ),
          useMaterial3: true,
        ),
        home: const StudentHomePage(),
      );
}

class StudentHomePage extends StatefulWidget {
  const StudentHomePage({super.key, this.hasSession = _defaultHasSession});

  final Future<bool> Function() hasSession;

  @override
  State<StudentHomePage> createState() => _StudentHomePageState();
}

class _StudentHomePageState extends State<StudentHomePage> {
  bool _checkingSession = true;
  bool _signedIn = false;
  bool _loggingOut = false;

  @override
  void initState() {
    super.initState();
    _restoreSession();
  }

  Future<void> _restoreSession() async {
    final signedIn = await widget.hasSession();
    if (!mounted) return;
    setState(() {
      _signedIn = signedIn;
      _checkingSession = false;
    });
  }

  Future<void> _openSignIn() async {
    final signedIn = await Navigator.of(context).push<bool>(
      MaterialPageRoute(builder: (_) => const SignInPage()),
    );
    if (signedIn == true && mounted) {
      setState(() => _signedIn = true);
    }
  }

  Future<void> _logout() async {
    setState(() => _loggingOut = true);
    await StudentAuthSession.instance.logout();
    if (!mounted) return;
    setState(() {
      _signedIn = false;
      _loggingOut = false;
    });
    ScaffoldMessenger.of(context).showSnackBar(
      const SnackBar(content: Text('از حساب کاربری خارج شدید.')),
    );
  }

  void _showComingSoon(BuildContext context, String feature) {
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(content: Text('$feature در مرحله توسعه است.')),
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('EduPlatform'), centerTitle: true),
        body: SafeArea(
          child: ListView(
            padding: const EdgeInsets.all(16),
            children: [
              Card(
                child: Padding(
                  padding: const EdgeInsets.all(20),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        'یادگیری را از اینجا شروع کن',
                        style: Theme.of(context).textTheme.headlineSmall,
                      ),
                      const SizedBox(height: 8),
                      Text(
                        'دوره‌های آموزشی، تمرین‌ها و آزمون‌های مدرسه در یک محیط یکپارچه.',
                        style: Theme.of(context).textTheme.bodyLarge,
                      ),
                      const SizedBox(height: 20),
                      if (_checkingSession)
                        const Center(child: CircularProgressIndicator())
                      else if (_signedIn)
                        SizedBox(
                          width: double.infinity,
                          child: OutlinedButton.icon(
                            onPressed: _loggingOut ? null : _logout,
                            icon: _loggingOut
                                ? const SizedBox(
                                    width: 18,
                                    height: 18,
                                    child: CircularProgressIndicator(
                                      strokeWidth: 2,
                                    ),
                                  )
                                : const Icon(Icons.logout),
                            label: Text(
                              _loggingOut ? 'در حال خروج...' : 'خروج از حساب',
                            ),
                          ),
                        )
                      else
                        SizedBox(
                          width: double.infinity,
                          child: FilledButton.icon(
                            onPressed: _openSignIn,
                            icon: const Icon(Icons.login),
                            label: const Text('ورود / ثبت‌نام'),
                          ),
                        ),
                      if (_signedIn && !_checkingSession) ...[
                        const SizedBox(height: 8),
                        Text(
                          'نشست کاربری روی این دستگاه فعال است.',
                          style: Theme.of(context).textTheme.bodySmall,
                        ),
                      ],
                    ],
                  ),
                ),
              ),
              const SizedBox(height: 12),
              Text('فضای آموزشی',
                  style: Theme.of(context).textTheme.titleLarge),
              const SizedBox(height: 8),
              _FeatureTile(
                icon: Icons.menu_book_outlined,
                title: 'دوره‌های منتشر شده',
                subtitle: 'جستجو و مشاهده دوره‌های منتشرشده',
                onTap: () => Navigator.of(context).push(
                  MaterialPageRoute(builder: (_) => const CourseCatalogPage()),
                ),
              ),
              _FeatureTile(
                icon: Icons.assignment_outlined,
                title: 'آزمون‌ها و تمرین‌ها',
                subtitle: 'تمرین درس‌ها و بررسی نتیجه آزمون‌ها',
                onTap: () => _showComingSoon(context, 'آزمون‌ها و تمرین‌ها'),
              ),
              _FeatureTile(
                icon: Icons.question_answer_outlined,
                title: 'پرسش و پاسخ با مدرس',
                subtitle: 'ثبت پرسش و پیگیری پاسخ مدرس',
                onTap: () => _showComingSoon(context, 'پرسش و پاسخ'),
              ),
              if (_signedIn && !_checkingSession)
                _FeatureTile(
                  icon: Icons.person_remove_outlined,
                  title: 'حذف حساب کاربری',
                  subtitle: 'درخواست حذف دائمی حساب دانش‌آموز',
                  onTap: () async {
                    final deleted = await Navigator.of(context).push<bool>(
                      MaterialPageRoute(
                        builder: (_) => const StudentAccountDeletionPage(),
                      ),
                    );
                    if (deleted == true && mounted) {
                      setState(() => _signedIn = false);
                    }
                  },
                ),
              const SizedBox(height: 16),
              Card(
                color: Theme.of(context).colorScheme.surfaceContainerHighest,
                child: const Padding(
                  padding: EdgeInsets.all(16),
                  child: Row(
                    children: [
                      Icon(Icons.school_outlined),
                      SizedBox(width: 12),
                      Expanded(
                        child: Text(
                          'شروع دوره ریاضی پایه هفتم در نسخه نخست پلتفرم',
                        ),
                      ),
                    ],
                  ),
                ),
              ),
            ],
          ),
        ),
      );
}

class SignInPage extends StatefulWidget {
  const SignInPage({super.key});

  @override
  State<SignInPage> createState() => _SignInPageState();
}

class _SignInPageState extends State<SignInPage> {
  final _phone = TextEditingController();
  final _code = TextEditingController();
  bool _codeRequested = false;
  bool _busy = false;
  String? _error;

  String _normalizedPhone() {
    final digits = _phone.text.replaceAll(RegExp(r'[^0-9+]'), '');
    if (digits.startsWith('+989') && digits.length == 13) return digits;
    if (digits.startsWith('09') && digits.length == 11) {
      return '+98${digits.substring(1)}';
    }
    if (digits.startsWith('989') && digits.length == 12) return '+$digits';
    throw const FormatException('شماره موبایل معتبر ایران را وارد کنید.');
  }

  Future<void> _requestCode() async {
    String phone;
    try {
      phone = _normalizedPhone();
    } on FormatException catch (error) {
      setState(() => _error = error.message);
      return;
    }

    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final response = await http
          .post(
            Uri.parse(
              '$apiBaseUrl/api/v1/identity/sign-in/request-code',
            ),
            headers: {'Content-Type': 'application/json'},
            body: jsonEncode({'phoneNumberE164': phone}),
          )
          .timeout(const Duration(seconds: 20));
      if (response.statusCode == 202) {
        setState(() => _codeRequested = true);
      } else if (response.statusCode == 429) {
        setState(() => _error =
            'درخواست‌های زیادی ارسال شده است. کمی بعد تلاش کنید.');
      } else if (response.statusCode == 503) {
        setState(() => _error = 'سرویس ورود در حال حاضر آماده نیست.');
      } else {
        setState(() => _error = 'درخواست کد ورود انجام نشد.');
      }
    } catch (_) {
      setState(() => _error = 'ارتباط با سرور برقرار نشد. آدرس API را بررسی کنید.');
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _verifyCode() async {
    String phone;
    try {
      phone = _normalizedPhone();
    } on FormatException catch (error) {
      setState(() => _error = error.message);
      return;
    }
    if (_code.text.trim().length < 4) {
      setState(() => _error = 'کد پیامک‌شده را وارد کنید.');
      return;
    }

    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final response = await http
          .post(
            Uri.parse(
              '$apiBaseUrl/api/v1/identity/sign-in/verify-code',
            ),
            headers: {'Content-Type': 'application/json'},
            body: jsonEncode({
              'phoneNumberE164': phone,
              'code': _code.text.trim(),
              'deviceLabel': 'Android student app',
            }),
          )
          .timeout(const Duration(seconds: 20));
      if (response.statusCode == 200) {
        final data = jsonDecode(response.body) as Map<String, dynamic>;
        await StudentAuthSession.instance.saveFromSignIn(data);
        if (!mounted) return;
        Navigator.of(context).pop(true);
      } else if (response.statusCode == 401) {
        setState(() => _error = 'کد ورود نامعتبر یا منقضی شده است.');
      } else if (response.statusCode == 429) {
        setState(() =>
            _error = 'درخواست‌های زیادی ارسال شده است. کمی بعد تلاش کنید.');
      } else {
        setState(() => _error = 'تأیید کد انجام نشد.');
      }
    } catch (_) {
      setState(() => _error = 'ارتباط با سرور برقرار نشد.');
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  void dispose() {
    _phone.dispose();
    _code.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('ورود دانش‌آموز')),
        body: SafeArea(
          child: ListView(
            padding: const EdgeInsets.all(24),
            children: [
              Text(
                'ورود با شماره موبایل',
                style: Theme.of(context).textTheme.headlineSmall,
              ),
              const SizedBox(height: 8),
              const Text(
                'برای ورود، کد یک‌بارمصرف به شماره همراه شما ارسال می‌شود.',
              ),
              const SizedBox(height: 24),
              TextField(
                controller: _phone,
                enabled: !_codeRequested && !_busy,
                keyboardType: TextInputType.phone,
                textDirection: TextDirection.ltr,
                decoration: const InputDecoration(
                  labelText: 'شماره موبایل',
                  hintText: '09123456789',
                  border: OutlineInputBorder(),
                ),
              ),
              if (_codeRequested) ...[
                const SizedBox(height: 16),
                TextField(
                  controller: _code,
                  enabled: !_busy,
                  keyboardType: TextInputType.number,
                  textDirection: TextDirection.ltr,
                  decoration: const InputDecoration(
                    labelText: 'کد پیامک‌شده',
                    border: OutlineInputBorder(),
                  ),
                ),
              ],
              if (_error != null) ...[
                const SizedBox(height: 12),
                Text(
                  _error!,
                  style: TextStyle(color: Theme.of(context).colorScheme.error),
                ),
              ],
              const SizedBox(height: 20),
              FilledButton(
                onPressed: _busy
                    ? null
                    : (_codeRequested ? _verifyCode : _requestCode),
                child: _busy
                    ? const SizedBox(
                        height: 20,
                        width: 20,
                        child: CircularProgressIndicator(strokeWidth: 2),
                      )
                    : Text(
                        _codeRequested ? 'تأیید و ورود' : 'دریافت کد ورود',
                      ),
              ),
              if (_codeRequested)
                TextButton(
                  onPressed: _busy
                      ? null
                      : () => setState(() {
                            _codeRequested = false;
                            _code.clear();
                            _error = null;
                          }),
                  child: const Text('تغییر شماره موبایل'),
                ),
            ],
          ),
        ),
      );
}

class _FeatureTile extends StatelessWidget {
  const _FeatureTile({
    required this.icon,
    required this.title,
    required this.subtitle,
    required this.onTap,
  });

  final IconData icon;
  final String title;
  final String subtitle;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) => Card(
        child: ListTile(
          leading: Icon(icon, size: 28),
          title: Text(title),
          subtitle: Text(subtitle),
          trailing: const Icon(Icons.chevron_left),
          onTap: onTap,
        ),
      );
}
