<?php
namespace LaravelDotnetReference;
require __DIR__.'/markdown-reference.php';
class ObservedMarkdown {
    public static function markdown($value) { return markdownCase($value, false, [], 'original'); }
    public static function inlineMarkdown($value) { return markdownCase($value, true, [], 'original'); }
}
class MarkdownCases { public function assertSame($expected, $actual) { if ($expected !== $actual) throw new \RuntimeException('Pinned Markdown assertion failed.'); } }
class_alias(MarkdownCases::class, 'PHPUnit\\Framework\\TestCase');
$replay = $argv[1].'/ReplayStrTest.php';
file_put_contents($replay, str_replace('use Illuminate\\Support\\Str;', 'use LaravelDotnetReference\\ObservedMarkdown as Str;', file_get_contents($argv[1].'/SupportStrTest.php')));
require $replay;
$test = new \Illuminate\Tests\Support\SupportStrTest;
$test->testMarkdown(); $test->testInlineMarkdown();
$original = count($events);
$subjects = ['', 'plain', '*hello world*', '# hello world', '[**Laravel**](https://laravel.com)', "a\nb", "a  \nb", "a\n\nb", "# title\n\nparagraph", '> quote', '- item', "- [ ] todo\n- [x] done", '| a | b |'."\n".'| :- | -: |'."\n".'| é | 1 |', '~~deleted~~ ~single~', 'http://example.com www.example.com user@example.com', 'ftp://example.com', '<script>x</script>', '<b>safe</b>', 'inline <title>x</title> end', '<iframe src="x"></iframe>', '<!-- comment -->', "<div>\nx\n</div>", '[bad](javascript:alert(1))', '[data](data:text/html,x)', '![x](data:image/png;base64,a)', '`a < b`', "```php\n<?php echo 1;\n```", "---\n", "1. one\n2. two", 'é😀 &amp; &#x1F600;', "a\0b", "bad\xfftext", "\tindented", '[x]: https://example.com'."\n\n".'[x]'];
foreach ($subjects as $input) foreach ([false,true] as $inline) markdownCase($input, $inline);
$configurations = [
    ['html_input'=>'strip'], ['html_input'=>'escape'], ['html_input'=>'bad'], ['html_input'=>null],
    ['allow_unsafe_links'=>false], ['allow_unsafe_links'=>null],
    ['disallowed_raw_html'=>['disallowed_tags'=>[]]], ['disallowed_raw_html'=>['disallowed_tags'=>['b','script']]],
    ['renderer'=>['soft_break'=>'<br>']], ['renderer'=>['block_separator'=>'|']], ['renderer'=>['inner_separator'=>'!']],
    ['renderer'=>['soft_break'=>'', 'block_separator'=>'', 'inner_separator'=>'']], ['renderer/soft_break'=>'ignored'], ['unknown'=>true],
    ['commonmark'=>['use_asterisk'=>false]], ['commonmark'=>['use_underscore'=>false]],
    ['commonmark'=>['use_asterisk'=>false,'use_underscore'=>false]], ['commonmark'=>['enable_em'=>false]],
    ['commonmark'=>['enable_strong'=>false]], ['commonmark'=>['enable_strong'=>false,'enable_em'=>false]],
    ['commonmark'=>['unordered_list_markers'=>['-']]],
    ['autolink'=>['allowed_protocols'=>['https'], 'default_protocol'=>'https']],
    ['autolink'=>['allowed_protocols'=>[], 'default_protocol'=>'ftp']],
    ['table'=>['wrap'=>['enabled'=>true]]], ['table'=>['wrap'=>['enabled'=>true,'tag'=>'section','attributes'=>['class'=>'scroll']]]],
    ['table'=>['alignment_attributes'=>['left'=>['class'=>['a','b']], 'right'=>['align'=>false,'data-x'=>true]]]],
    ['max_nesting_level'=>0], ['max_nesting_level'=>1], ['max_nesting_level'=>2],
    ['max_delimiters_per_line'=>0], ['max_delimiters_per_line'=>1], ['max_delimiters_per_line'=>3],
    ['table'=>['max_autocompleted_cells'=>0]],
];
$configurationSubjects = ['plain', '<b>x</b>', "<script>\nx\n</script>\n\nafter", "<div>x</div>\n\ntext", '<i></i>', '[x](javascript:x) ![x](data:text/html,x) <javascript:x>', '[x](data:image/png;base64,a)', "a\nb\n\nc", "# a\n\n> b\n\n- c", '*a* **b** ***c*** _d_ __e__', '- a'."\n".'+ b'."\n".'* c', 'www.example.com http://example.com https://example.com ftp://example.com user@example.com', "| a | b |\n| :- | -: |\n| x |", "> a\n> > b\n> > > c", "*a* *b*\n*c* *d*", "- a\n  - b\n    - c", "bad\xfftext"];
foreach ($configurationSubjects as $input) foreach ($configurations as $options) foreach ([false,true] as $inline) markdownCase($input, $inline, $options);
$nestingSubjects = [
    "  first\n    second\n third", "a\n---", "a\n===", "a\n# b", "a\n> b", "> a\n>\n> # b\n>\n> > c",
    "- a\n- b\n\n- c", "- a\n+ b\n* c", "- a\n  - b\n    - c\n      # d", "1. a\n2. b\n\n3. c",
    "> - a\n>   - b\n>     - c", "- > a\n  > > b", "```x\na\n```\n\n~~~\nb\n~~~",
    "a\n\nb\n\n---", "[x]: /uri\n\n[x]", "| a | b |\n| - | - |\n| x |\n\n| c | d |\n| - | - |\n| y |",
];
foreach ($nestingSubjects as $input) foreach ([0,1,2,3,4,5,6] as $level) foreach ([false,true] as $inline) markdownCase($input, $inline, ['max_nesting_level'=>$level]);
$tableSubjects = [
    "| a | b | c |\n| - | - | - |\n| x |\n| y |\n| z |", "| a | b | c |\n| - | - | - |\n| x ||\n| y | |\n| z |   |",
    "a | b | c\n- | - | -\nx\ny |\nz ||", "a | b | c\n- | - | -\nx | \\|\ny | `a\\|b` | z",
    "a | b\n- | -\nx\n\nc | d\n- | -\ny", "| a | b |\n| - | - |\n||\n| | |",
];
foreach ($tableSubjects as $input) foreach ([0,1,2,3,4,10_000] as $maximum) foreach ([false,true] as $inline) markdownCase($input, $inline, ['table'=>['max_autocompleted_cells'=>$maximum]]);
foreach ([['-*'],['•'],['😀😃'],['','-'],['']] as $markers) foreach (["- a\n* b\n+ c", "• a\n• b", "😀 a\n😀 b\n😃 c", "😀 a\n   nested\n\n😀 b"] as $input) foreach ([false,true] as $inline) markdownCase($input, $inline, ['commonmark'=>['unordered_list_markers'=>$markers]]);
file_put_contents($argv[2], json_encode(['originalMethods'=>['testMarkdown','testInlineMarkdown'], 'originalAssertions'=>$original, 'cases'=>$events], JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
