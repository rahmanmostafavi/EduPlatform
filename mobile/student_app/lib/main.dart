import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';

void main() {
  runApp(const EduPlatformStudentApp());
}

class EduPlatformStudentApp extends StatelessWidget {
  const EduPlatformStudentApp({super.key});

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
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
        colorScheme: ColorScheme.fromSeed(seedColor: const Color(0xFF3157A4)),
        useMaterial3: true,
      ),
      home: const StudentHomePage(),
    );
  }
}

class StudentHomePage extends StatelessWidget {
  const StudentHomePage({super.key});

  void _showComingSoon(BuildContext context, String feature) {
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(content: Text('$feature در مرحله توسعه است.')),
    );
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(
        title: const Text('EduPlatform'),
        centerTitle: true,
      ),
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
                    SizedBox(
                      width: double.infinity,
                      child: FilledButton.icon(
                        onPressed: () => _showComingSoon(context, 'ورود و ثبت‌نام'),
                        icon: const Icon(Icons.login),
                        label: const Text('ورود / ثبت‌نام'),
                      ),
                    ),
                  ],
                ),
              ),
            ),
            const SizedBox(height: 12),
            Text('فضای آموزشی', style: Theme.of(context).textTheme.titleLarge),
            const SizedBox(height: 8),
            _FeatureTile(
              icon: Icons.menu_book_outlined,
              title: 'دوره‌های من',
              subtitle: 'مشاهده دوره‌های خریداری‌شده و ادامه یادگیری',
              onTap: () => _showComingSoon(context, 'دوره‌های من'),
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
            const SizedBox(height: 16),
            Card(
              color: Theme.of(context).colorScheme.surfaceContainerHighest,
              child: const Padding(
                padding: EdgeInsets.all(16),
                child: Row(
                  children: [
                    Icon(Icons.school_outlined),
                    SizedBox(width: 12),
                    Expanded(child: Text('شروع دوره ریاضی پایه هفتم در نسخه نخست پلتفرم')),
                  ],
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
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
  Widget build(BuildContext context) {
    return Card(
      child: ListTile(
        leading: Icon(icon, size: 28),
        title: Text(title),
        subtitle: Text(subtitle),
        trailing: const Icon(Icons.chevron_left),
        onTap: onTap,
      ),
    );
  }
}
