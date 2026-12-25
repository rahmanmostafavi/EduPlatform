// ignore_for_file: deprecated_member_use

import 'dart:async';
import 'dart:convert';

import 'package:eduplatform_student/catalog_page.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

void main() {
  testWidgets('catalog renders published course items from API', (tester) async {
    final client = MockClient((request) async {
      expect(request.url.path, '/api/v1/catalog/courses');
      expect(request.url.queryParameters['page'], '1');
      expect(request.url.queryParameters['pageSize'], '50');
      return http.Response(
        jsonEncode({
          'items': [
            {
              'courseId': '00000000-0000-0000-0000-000000000001',
              'versionId': '00000000-0000-0000-0000-000000000002',
              'title': 'ریاضی پایه هفتم',
              'description': 'آموزش مفاهیم ریاضی',
              'subjectCode': 'MATH',
              'gradeLevel': 7,
              'publishedAt': '2026-12-25T10:00:00Z',
            },
          ],
          'page': 1,
          'pageSize': 50,
          'totalItems': 1,
          'totalPages': 1,
        }),
        200,
        headers: {'content-type': 'application/json'},
      );
    });

    await tester.pumpWidget(
      MaterialApp(home: CourseCatalogPage(client: client)),
    );
    await tester.pumpAndSettle();

    expect(find.text('ریاضی پایه هفتم'), findsOneWidget);
    expect(find.text('آموزش مفاهیم ریاضی'), findsOneWidget);
    expect(find.text('پایه 7 • MATH'), findsOneWidget);
  });

  testWidgets('catalog shows retry state when API returns an error',
      (tester) async {
    final client = MockClient((_) async => http.Response('Unavailable', 503));

    await tester.pumpWidget(
      MaterialApp(home: CourseCatalogPage(client: client)),
    );
    await tester.pumpAndSettle();

    expect(
      find.text('دریافت فهرست دوره‌ها انجام نشد. اتصال به سرور را بررسی کنید.'),
      findsOneWidget,
    );
    expect(find.text('تلاش دوباره'), findsOneWidget);
  });

  testWidgets('catalog displays empty state for no published courses',
      (tester) async {
    final client = MockClient((_) async => http.Response(
          jsonEncode({'items': [], 'page': 1, 'pageSize': 50,
            'totalItems': 0, 'totalPages': 0}),
          200,
          headers: {'content-type': 'application/json'},
        ));

    await tester.pumpWidget(
      MaterialApp(home: CourseCatalogPage(client: client)),
    );
    await tester.pumpAndSettle();

    expect(find.text('هنوز دوره‌ای منتشر نشده است.'), findsOneWidget);
  });
  testWidgets('catalog sends search query and clears it on reset',
      (tester) async {
    final requestedSearches = <String?>[];
    final client = MockClient((request) async {
      requestedSearches.add(request.url.queryParameters['search']);
      return http.Response(
        jsonEncode({'items': [], 'page': 1, 'pageSize': 50,
          'totalItems': 0, 'totalPages': 0}),
        200,
        headers: {'content-type': 'application/json'},
      );
    });

    await tester.pumpWidget(
      MaterialApp(home: CourseCatalogPage(client: client)),
    );
    await tester.pumpAndSettle();

    await tester.enterText(find.byKey(const ValueKey('catalog-search')), 'ریاضی');
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pumpAndSettle();
    expect(requestedSearches.last, 'ریاضی');
    expect(find.text('دوره‌ای مطابق جستجو پیدا نشد.'), findsOneWidget);

    await tester.tap(find.byTooltip('پاک کردن جستجو'));
    await tester.pumpAndSettle();
    expect(requestedSearches.last, isNull);
    expect(find.text('هنوز دوره‌ای منتشر نشده است.'), findsOneWidget);
  });


  testWidgets('catalog navigates between API pages', (tester) async {
    final requestedPages = <String?>[];
    final client = MockClient((request) async {
      final page = request.url.queryParameters['page'];
      requestedPages.add(page);
      final title = page == '2' ? 'دوره صفحه دوم' : 'دوره صفحه اول';
      return http.Response(
        jsonEncode({
          'items': [
            {
              'title': title,
              'description': 'شرح دوره',
              'subjectCode': 'MATH',
              'gradeLevel': 7,
            },
          ],
          'page': int.parse(page ?? '1'),
          'pageSize': 50,
          'totalItems': 51,
          'totalPages': 2,
        }),
        200,
        headers: {'content-type': 'application/json'},
      );
    });

    await tester.pumpWidget(
      MaterialApp(home: CourseCatalogPage(client: client)),
    );
    await tester.pumpAndSettle();

    expect(find.text('دوره صفحه اول'), findsOneWidget);
    expect(find.text('صفحه 1 از 2'), findsOneWidget);

    await tester.tap(find.text('بعدی'));
    await tester.pumpAndSettle();

    expect(requestedPages.last, '2');
    expect(find.text('دوره صفحه دوم'), findsOneWidget);
    expect(find.text('صفحه 2 از 2'), findsOneWidget);

    await tester.tap(find.text('قبلی'));
    await tester.pumpAndSettle();

    expect(requestedPages.last, '1');
    expect(find.text('دوره صفحه اول'), findsOneWidget);
  });


  testWidgets('catalog applies grade and subject filters', (tester) async {
    final requestedFilters = <Map<String, String>>[];
    final client = MockClient((request) async {
      requestedFilters.add(request.url.queryParameters);
      return http.Response(
        jsonEncode({
          'items': [],
          'page': 1,
          'pageSize': 50,
          'totalItems': 0,
          'totalPages': 0,
        }),
        200,
        headers: {'content-type': 'application/json'},
      );
    });

    await tester.pumpWidget(
      MaterialApp(home: CourseCatalogPage(client: client)),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.text('همه پایه‌ها'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('پایه 7').last);
    await tester.pumpAndSettle();

    await tester.enterText(find.byType(TextField).last, 'MATH');
    await tester.tap(find.text('اعمال فیلترها'));
    await tester.pumpAndSettle();

    expect(requestedFilters.last['gradeLevel'], '7');
    expect(requestedFilters.last['subjectCode'], 'MATH');
    expect(requestedFilters.last['page'], '1');
  });


  testWidgets('catalog shows filter-specific empty state', (tester) async {
    final client = MockClient((request) async => http.Response(
          jsonEncode({
            'items': [],
            'page': 1,
            'pageSize': 50,
            'totalItems': 0,
            'totalPages': 0,
          }),
          200,
          headers: {'content-type': 'application/json'},
        ));

    await tester.pumpWidget(
      MaterialApp(home: CourseCatalogPage(client: client)),
    );
    await tester.pumpAndSettle();

    await tester.enterText(find.byType(TextField).last, 'MATH');
    await tester.tap(find.text('اعمال فیلترها'));
    await tester.pumpAndSettle();

    expect(find.text('دوره‌ای مطابق فیلترها پیدا نشد.'), findsOneWidget);
    expect(find.text('هنوز دوره‌ای منتشر نشده است.'), findsNothing);
  });


  testWidgets('latest catalog request wins when responses arrive out of order',
      (tester) async {
    final firstResponse = Completer<http.Response>();
    var requestCount = 0;
    final client = MockClient((request) async {
      requestCount++;
      if (requestCount == 1) return firstResponse.future;
      return http.Response(
        jsonEncode({
          'items': [
            {
              'title': 'نتیجه جدید',
              'description': 'شرح',
              'subjectCode': 'MATH',
              'gradeLevel': 7,
            },
          ],
          'page': 1,
          'pageSize': 50,
          'totalItems': 1,
          'totalPages': 1,
        }),
        200,
        headers: {'content-type': 'application/json'},
      );
    });

    await tester.pumpWidget(
      MaterialApp(home: CourseCatalogPage(client: client)),
    );
    await tester.pump();

    await tester.enterText(find.byKey(const ValueKey('catalog-search')), 'جدید');
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pumpAndSettle();

    expect(find.text('نتیجه جدید'), findsOneWidget);

    firstResponse.complete(http.Response(
      jsonEncode({
        'items': [
          {
            'title': 'نتیجه قدیمی',
            'description': 'شرح',
            'subjectCode': 'MATH',
            'gradeLevel': 7,
          },
        ],
        'page': 1,
        'pageSize': 50,
        'totalItems': 1,
        'totalPages': 1,
      }),
      200,
      headers: {'content-type': 'application/json'},
    ));
    await tester.pump();
    await tester.pumpAndSettle();

    expect(find.text('نتیجه جدید'), findsOneWidget);
    expect(find.text('نتیجه قدیمی'), findsNothing);
  });


  testWidgets('catalog clear-all removes search and every filter', (tester) async {
    final requestedQueries = <Map<String, String>>[];
    final client = MockClient((request) async {
      requestedQueries.add(request.url.queryParameters);
      return http.Response(
        jsonEncode({
          'items': [],
          'page': 1,
          'pageSize': 50,
          'totalItems': 0,
          'totalPages': 0,
        }),
        200,
        headers: {'content-type': 'application/json'},
      );
    });

    await tester.pumpWidget(
      MaterialApp(home: CourseCatalogPage(client: client)),
    );
    await tester.pumpAndSettle();

    await tester.enterText(find.byKey(const ValueKey('catalog-search')), 'ریاضی');
    await tester.tap(find.text('همه پایه‌ها'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('پایه 7').last);
    await tester.pumpAndSettle();
    await tester.enterText(find.byType(TextField).last, 'MATH');
    await tester.tap(find.text('اعمال فیلترها'));
    await tester.pumpAndSettle();

    expect(requestedQueries.last['search'], 'ریاضی');
    expect(requestedQueries.last['gradeLevel'], '7');
    expect(requestedQueries.last['subjectCode'], 'MATH');

    await tester.tap(find.text('پاک کردن همه فیلترها'));
    await tester.pumpAndSettle();

    expect(requestedQueries.last.containsKey('search'), isFalse);
    expect(requestedQueries.last.containsKey('gradeLevel'), isFalse);
    expect(requestedQueries.last.containsKey('subjectCode'), isFalse);
    expect(find.text('هنوز دوره‌ای منتشر نشده است.'), findsOneWidget);
  });

}
