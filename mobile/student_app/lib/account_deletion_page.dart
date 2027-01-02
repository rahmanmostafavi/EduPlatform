import 'package:material_ui/material_ui.dart';

import 'account_deletion.dart';
import 'auth_session.dart';

class StudentAccountDeletionPage extends StatefulWidget {
  const StudentAccountDeletionPage({super.key, this.client});

  final StudentAccountDeletionClient? client;

  @override
  State<StudentAccountDeletionPage> createState() =>
      _StudentAccountDeletionPageState();
}

class _StudentAccountDeletionPageState
    extends State<StudentAccountDeletionPage> {
  late final StudentAccountDeletionClient _client = widget.client ??
      StudentAccountDeletionClient(session: StudentAuthSession.instance);
  final _codeController = TextEditingController();
  bool _requested = false;
  bool _busy = false;
  bool _confirmedWarning = false;
  String? _error;

  Future<void> _requestCode() async {
    if (!_confirmedWarning) {
      setState(() => _error = 'ابتدا پیامدهای حذف دائمی حساب را تأیید کنید.');
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await _client.requestConfirmationCode();
      if (!mounted) return;
      setState(() => _requested = true);
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('در صورت واجد شرایط بودن حساب، کد ارسال می‌شود.')),
      );
    } on StudentDeletionAuthenticationException {
      if (mounted) setState(() => _error = 'برای حذف حساب ابتدا وارد حساب شوید.');
    } on StudentAccountDeletionException catch (error) {
      if (mounted) setState(() => _error = _messageForStatus(error.statusCode));
    } catch (_) {
      if (mounted) setState(() => _error = 'ارتباط با سرور برقرار نشد. حذف حساب انجام نشده است.');
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _confirmDeletion() async {
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await _client.confirmDeletion(_codeController.text);
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('حذف حساب توسط سرور تأیید شد.')),
      );
      Navigator.of(context).pop(true);
    } on FormatException catch (error) {
      if (mounted) setState(() => _error = error.message);
    } on StudentDeletionAuthenticationException {
      if (mounted) setState(() => _error = 'نشست معتبر نیست؛ دوباره وارد شوید.');
    } on StudentAccountDeletionException catch (error) {
      if (mounted) setState(() => _error = _messageForStatus(error.statusCode));
    } catch (_) {
      if (mounted) setState(() => _error = 'ارتباط با سرور برقرار نشد؛ وضعیت حذف تأیید نشده است.');
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  String _messageForStatus(int status) => switch (status) {
        400 => 'کد تأیید نامعتبر است یا حذف حساب ممکن نیست.',
        401 => 'نشست کاربری معتبر نیست؛ دوباره وارد شوید.',
        429 => 'تعداد درخواست‌ها بیش از حد مجاز است. بعداً تلاش کنید.',
        503 => 'سرویس حذف حساب موقتاً در دسترس نیست.',
        _ => 'درخواست انجام نشد (خطای $status).',
      };

  @override
  void dispose() {
    _codeController.dispose();
    if (widget.client == null) _client.close();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('حذف حساب کاربری')),
        body: ListView(
          padding: const EdgeInsets.all(20),
          children: [
            Card(
              color: Theme.of(context).colorScheme.errorContainer,
              child: Padding(
                padding: const EdgeInsets.all(16),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    const Row(
                      children: [
                        Icon(Icons.warning_amber_rounded),
                        SizedBox(width: 8),
                        Expanded(
                          child: Text('حذف حساب دائمی و غیرقابل بازگشت است.'),
                        ),
                      ],
                    ),
                    const SizedBox(height: 12),
                    const Text(
                      'با تأیید حذف، حساب و نشست‌های فعال غیرفعال می‌شوند و دسترسی به دوره‌های خریداری‌شده متوقف خواهد شد. '
                      'محتوای رمزگذاری‌شده ممکن است تا زمان اتصال دوباره روی دستگاه آفلاین باقی بماند؛ '
                      'پس از دریافت لغو مجوز، پخش آن باید متوقف شود.',
                    ),
                    const SizedBox(height: 8),
                    const Text(
                      'حذف حساب، به معنی بازپرداخت خودکار خریدها یا پاک‌شدن فوری فایل‌های آفلاین نیست.',
                    ),
                  ],
                ),
              ),
            ),
            CheckboxListTile(
              contentPadding: EdgeInsets.zero,
              value: _confirmedWarning,
              onChanged: _busy
                  ? null
                  : (value) => setState(() {
                        _confirmedWarning = value ?? false;
                        _error = null;
                      }),
              title: const Text('پیامدهای حذف دائمی حساب را خوانده‌ام و می‌پذیرم.'),
              controlAffinity: ListTileControlAffinity.leading,
            ),
            if (_requested) ...[
              const SizedBox(height: 12),
              TextField(
                controller: _codeController,
                enabled: !_busy,
                keyboardType: TextInputType.number,
                textDirection: TextDirection.ltr,
                maxLength: 6,
                decoration: const InputDecoration(
                  labelText: 'کد تأیید پیامک‌شده',
                  border: OutlineInputBorder(),
                ),
              ),
            ],
            if (_error != null) ...[
              const SizedBox(height: 8),
              Text(_error!, style: TextStyle(color: Theme.of(context).colorScheme.error)),
            ],
            const SizedBox(height: 16),
            FilledButton(
              style: FilledButton.styleFrom(
                backgroundColor: Theme.of(context).colorScheme.error,
                foregroundColor: Theme.of(context).colorScheme.onError,
              ),
              onPressed: _busy
                  ? null
                  : (_requested ? _confirmDeletion : _requestCode),
              child: _busy
                  ? const SizedBox(
                      width: 20,
                      height: 20,
                      child: CircularProgressIndicator(strokeWidth: 2),
                    )
                  : Text(_requested ? 'تأیید نهایی و حذف حساب' : 'ارسال کد تأیید'),
            ),
          ],
        ),
      );
}
