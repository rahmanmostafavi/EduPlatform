import 'package:eduplatform_student/main.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  testWidgets('Student home displays the Persian learning entry point', (tester) async {
    await tester.pumpWidget(const EduPlatformStudentApp());

    expect(find.text('یادگیری را از اینجا شروع کن'), findsOneWidget);
    expect(find.text('ورود / ثبت‌نام'), findsOneWidget);
    expect(find.text('دوره‌های من'), findsOneWidget);
    expect(find.text('آزمون‌ها و تمرین‌ها'), findsOneWidget);
  });
}
