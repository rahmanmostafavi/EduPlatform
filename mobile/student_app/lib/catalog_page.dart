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
  bool _loading = true;
  String? _error;
  List<_Course> _courses = const [];

  @override
  void initState() {
    super.initState();
    _loadCourses();
  }

  Future<void> _loadCourses() async {
    setState(() {
      _loading = true;
      _error = null;
    });

    try {
      final query = <String, String>{'page': '1', 'pageSize': '50'};
      final search = _searchController.text.trim();
      if (search.isNotEmpty) query['search'] = search;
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
      final courses = items
          .map((item) => _Course.fromJson(item as Map<String, dynamic>))
          .toList(growable: false);

      if (!mounted) return;
      setState(() {
        _courses = courses;
        _loading = false;
      });
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _error = 'دریافت فهرست دوره‌ها انجام نشد. اتصال به سرور را بررسی کنید.';
        _loading = false;
      });
    }
  }

  @override
  void dispose() {
    _searchController.dispose();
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
                child: TextField(
                  controller: _searchController,
                  textInputAction: TextInputAction.search,
                  onSubmitted: (_) => _loadCourses(),
                  decoration: InputDecoration(
                    labelText: 'جستجوی دوره',
                    hintText: 'نام دوره، درس یا توضیحات',
                    prefixIcon: const Icon(Icons.search),
                    suffixIcon: IconButton(
                      tooltip: 'پاک کردن جستجو',
                      onPressed: () {
                        _searchController.clear();
                        _loadCourses();
                      },
                      icon: const Icon(Icons.clear),
                    ),
                    border: const OutlineInputBorder(),
                  ),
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
                                  _searchController.text.trim().isEmpty
                                      ? 'هنوز دوره‌ای منتشر نشده است.'
                                      : 'دوره‌ای مطابق جستجو پیدا نشد.',
                                ),
                              )
                            : RefreshIndicator(
                                onRefresh: _loadCourses,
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
