// ignore_for_file: deprecated_member_use

import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:http/http.dart' as http;

const _catalogApiBaseUrl = String.fromEnvironment(
  'EDUPLATFORM_API_URL',
  defaultValue: 'https://localhost:5001',
);

class CourseCatalogPage extends StatefulWidget {
  const CourseCatalogPage({super.key, this.client});

  final http.Client? client;

  @override
  State<CourseCatalogPage> createState() => _CourseCatalogPageState();
}

class _CourseCatalogPageState extends State<CourseCatalogPage> {
  late final http.Client _client = widget.client ?? http.Client();
  final _searchController = TextEditingController();
  final _subjectController = TextEditingController();
  int? _gradeLevel;
  bool _loading = true;
  String? _error;
  List<_Course> _courses = const [];
  int _page = 1;
  int _totalPages = 0;
  int _requestGeneration = 0;

  @override
  void initState() {
    super.initState();
    _loadCourses();
  }

  Future<void> _loadCourses({int page = 1}) async {
    final requestGeneration = ++_requestGeneration;
    setState(() {
      _loading = true;
      _error = null;
    });

    try {
      final query = <String, String>{'page': '$page', 'pageSize': '50'};
      final search = _searchController.text.trim();
      if (search.isNotEmpty) query['search'] = search;
      final subjectCode = _subjectController.text.trim();
      if (subjectCode.isNotEmpty) query['subjectCode'] = subjectCode;
      if (_gradeLevel != null) query['gradeLevel'] = '$_gradeLevel';
      final uri = Uri.parse('$_catalogApiBaseUrl/api/v1/catalog/courses')
          .replace(queryParameters: query);
      final response = await _client.get(uri, headers: {
        'Accept': 'application/json',
      }).timeout(const Duration(seconds: 25));

      if (response.statusCode != 200) {
        throw Exception('پاسخ سرور ${response.statusCode}');
      }

      final payload = jsonDecode(response.body) as Map<String, dynamic>;
      final items = payload['items'] as List<dynamic>? ?? const [];
      final totalPages = payload['totalPages'] as int? ?? 0;
      final courses = items
          .map((item) => _Course.fromJson(item as Map<String, dynamic>))
          .toList(growable: false);

      if (!mounted || requestGeneration != _requestGeneration) return;
      setState(() {
        _courses = courses;
        _page = page;
        _totalPages = totalPages;
        _loading = false;
      });
    } catch (_) {
      if (!mounted || requestGeneration != _requestGeneration) return;
      setState(() {
        _error = 'دریافت فهرست دوره‌ها انجام نشد. اتصال به سرور را بررسی کنید.';
        _loading = false;
      });
    }
  }

  @override
  void dispose() {
    _searchController.dispose();
    _subjectController.dispose();
    if (widget.client == null) _client.close();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('دوره‌های آموزشی')),
        body: SafeArea(
          child: Column(
            children: [
              Padding(
                padding: const EdgeInsets.fromLTRB(16, 12, 16, 8),
                child: Column(
                  children: [
                    TextField(
                      key: const ValueKey('catalog-search'),
                      controller: _searchController,
                      textInputAction: TextInputAction.search,
                      onSubmitted: (_) => _loadCourses(page: 1),
                      decoration: InputDecoration(
                        labelText: 'جستجوی دوره',
                        hintText: 'نام دوره، درس یا توضیحات',
                        prefixIcon: const Icon(Icons.search),
                        suffixIcon: IconButton(
                          tooltip: 'پاک کردن جستجو',
                          onPressed: () {
                            _searchController.clear();
                            _loadCourses(page: 1);
                          },
                          icon: const Icon(Icons.clear),
                        ),
                        border: const OutlineInputBorder(),
                      ),
                    ),
                    const SizedBox(height: 10),
                    Row(
                      children: [
                        Expanded(
                          child: DropdownButtonFormField<int?>(
                            value: _gradeLevel,
                            decoration: const InputDecoration(
                              labelText: 'پایه تحصیلی',
                              border: OutlineInputBorder(),
                            ),
                            items: [
                              const DropdownMenuItem<int?>(
                                value: null,
                                child: Text('همه پایه‌ها'),
                              ),
                              ...List.generate(
                                12,
                                (index) => DropdownMenuItem<int?>(
                                  value: index + 1,
                                  child: Text('پایه ${index + 1}'),
                                ),
                              ),
                            ],
                            onChanged: (value) =>
                                setState(() => _gradeLevel = value),
                          ),
                        ),
                        const SizedBox(width: 10),
                        Expanded(
                          child: TextField(
                            controller: _subjectController,
                            textInputAction: TextInputAction.done,
                            decoration: const InputDecoration(
                              labelText: 'کد درس',
                              hintText: 'مثلاً MATH',
                              border: OutlineInputBorder(),
                            ),
                            onSubmitted: (_) => _loadCourses(page: 1),
                          ),
                        ),
                      ],
                    ),
                    const SizedBox(height: 8),
                    SizedBox(
                      width: double.infinity,
                      child: FilledButton.icon(
                        onPressed: () => _loadCourses(page: 1),
                        icon: const Icon(Icons.filter_alt_outlined),
                        label: const Text('اعمال فیلترها'),
                      ),
                    ),
                    Align(
                      alignment: Alignment.centerLeft,
                      child: TextButton.icon(
                        onPressed: _searchController.text.isEmpty &&
                                _subjectController.text.isEmpty &&
                                _gradeLevel == null
                            ? null
                            : () {
                                _searchController.clear();
                                _subjectController.clear();
                                setState(() => _gradeLevel = null);
                                _loadCourses(page: 1);
                              },
                        icon: const Icon(Icons.filter_alt_off),
                        label: const Text('پاک کردن همه فیلترها'),
                      ),
                    ),
                  ],
                ),
              ),
              Expanded(
                child: _loading
                    ? const Center(child: CircularProgressIndicator())
                    : _error != null
                        ? Center(
                            child: Padding(
                              padding: const EdgeInsets.all(24),
                              child: Column(
                                mainAxisSize: MainAxisSize.min,
                                children: [
                                  Text(_error!, textAlign: TextAlign.center),
                                  const SizedBox(height: 16),
                                  FilledButton.icon(
                                    onPressed: _loadCourses,
                                    icon: const Icon(Icons.refresh),
                                    label: const Text('تلاش دوباره'),
                                  ),
                                ],
                              ),
                            ),
                          )
                        : _courses.isEmpty
                            ? Center(
                                child: Text(
                                  _searchController.text.trim().isNotEmpty
                                      ? 'دوره‌ای مطابق جستجو پیدا نشد.'
                                      : (_subjectController.text.trim().isNotEmpty ||
                                              _gradeLevel != null)
                                          ? 'دوره‌ای مطابق فیلترها پیدا نشد.'
                                          : 'هنوز دوره‌ای منتشر نشده است.',
                                ),
                              )
                            : Column(
                                children: [
                                  Expanded(
                                    child: RefreshIndicator(
                                      onRefresh: () => _loadCourses(page: _page),
                                      child: ListView.separated(
                                        padding: const EdgeInsets.all(16),
                                        itemCount: _courses.length,
                                        separatorBuilder: (_, __) =>
                                            const SizedBox(height: 8),
                                        itemBuilder: (context, index) {
                                          final course = _courses[index];
                                          return Card(
                                            child: Padding(
                                              padding: const EdgeInsets.all(16),
                                              child: Column(
                                                crossAxisAlignment:
                                                    CrossAxisAlignment.start,
                                                children: [
                                                  Text(
                                                    course.title,
                                                    style: Theme.of(context)
                                                        .textTheme
                                                        .titleMedium,
                                                  ),
                                                  const SizedBox(height: 8),
                                                  Text(course.description),
                                                  const SizedBox(height: 12),
                                                  Text(
                                                    'پایه ${course.gradeLevel} • ${course.subjectCode}',
                                                    style: Theme.of(context)
                                                        .textTheme
                                                        .bodySmall,
                                                  ),
                                                ],
                                              ),
                                            ),
                                          );
                                        },
                                      ),
                                    ),
                                  ),
                                  Padding(
                                    padding: const EdgeInsets.fromLTRB(16, 4, 16, 12),
                                    child: Row(
                                      mainAxisAlignment: MainAxisAlignment.spaceBetween,
                                      children: [
                                        OutlinedButton.icon(
                                          onPressed: _page > 1 && !_loading
                                              ? () => _loadCourses(page: _page - 1)
                                              : null,
                                          icon: const Icon(Icons.chevron_right),
                                          label: const Text('قبلی'),
                                        ),
                                        Text('صفحه $_page از $_totalPages'),
                                        OutlinedButton.icon(
                                          onPressed: _page < _totalPages && !_loading
                                              ? () => _loadCourses(page: _page + 1)
                                              : null,
                                          icon: const Icon(Icons.chevron_left),
                                          label: const Text('بعدی'),
                                        ),
                                      ],
                                    ),
                                  ),
                                ],
                              ),
              ),
            ],
          ),
        ),
      );
}

class _Course {
  const _Course({
    required this.title,
    required this.description,
    required this.subjectCode,
    required this.gradeLevel,
  });

  final String title;
  final String description;
  final String subjectCode;
  final int gradeLevel;

  factory _Course.fromJson(Map<String, dynamic> json) => _Course(
        title: json['title'] as String? ?? '',
        description: json['description'] as String? ?? '',
        subjectCode: json['subjectCode'] as String? ?? '',
        gradeLevel: json['gradeLevel'] as int? ?? 0,
      );
}
