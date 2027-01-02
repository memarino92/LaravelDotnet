<?php
require $argv[3];
if (PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
use Symfony\Component\Console\Formatter\OutputFormatter;
use Symfony\Component\Console\Formatter\OutputFormatterStyle;
use Symfony\Component\Console\Output\AnsiColorMode;
use Symfony\Component\Console\Terminal;
use Symfony\Component\Console\Tests\Formatter\TableCell;
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-formatter'];
foreach ($spec['runtimeFiles'] as $file=>$hash) if (hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned formatter source changed: '.$file);
if (hash_file('sha256',$argv[1].'/OutputFormatterTest.php')!==$spec['files']['Tests/Formatter/OutputFormatterTest.php']) throw new RuntimeException('Original formatter tests changed.');
require $argv[1].'/OutputFormatterTest.php';
function packed($text) { return $text!==null && strlen($text)>4096 ? ['gzip'=>base64_encode(gzencode($text))] : $text; }
function request($message,$width,$origin) { return compact('message','width','origin'); }
$requests=[]; $tokens=PhpToken::tokenize(file_get_contents($argv[1].'/OutputFormatterTest.php')); $seen=[];
for($index=0;$index<count($tokens);$index++) {
    if ($tokens[$index]->id!==T_OBJECT_OPERATOR) continue;
    $next=$index+1; while(isset($tokens[$next]) && $tokens[$next]->isIgnorable()) $next++;
    if (!isset($tokens[$next]) || !in_array($tokens[$next]->text,['format','formatAndWrap'],true)) continue;
    $next++; while(isset($tokens[$next]) && $tokens[$next]->isIgnorable()) $next++; if (($tokens[$next]->text??'')!=='(') continue;
    $depth=1; $expression=''; $literal=true;
    for($next++;$next<count($tokens);$next++) {
        $token=$tokens[$next]; if ($token->text==='(') $depth++; if ($token->text===')' && --$depth===0) break;
        if ($token->id===T_VARIABLE) $literal=false;
        $expression.=$token->text;
    }
    if (!$literal) continue;
    $arguments=eval('use Symfony\\Component\\Console\\Formatter\\OutputFormatter; use Symfony\\Component\\Console\\Tests\\Formatter\\TableCell; return ['.$expression.'];'); $message=isset($arguments[0]) ? (string)$arguments[0] : null; $width=$arguments[1]??0;
    $key=serialize([$message,$width]); if (isset($seen[$key])) continue; $seen[$key]=true;
    $requests[]=request($message,$width,'original-literal');
}
foreach (Symfony\Component\Console\Tests\Formatter\OutputFormatterTest::provideInlineStyleOptionsCases() as $arguments) {
    $tag=$arguments[0]; $input=$arguments[2]??'';
    $requests[]=request($tag.($input??'').'</>',0,'original-inline-provider');
    $requests[]=request($tag.($input??'').'</'.substr($tag,1,-1).'>',0,'original-inline-provider');
}
$messages=[null,'','<INFO>A</INFO>','<>','</info>','<info><error>x</info>y</error>','<error>x</info>','<fg=0>x</>','<fg=bad>x</>','<options=bad>x</>','<K>x</K>','<fg=red;options=bold,underscore>x</>','<href=https://example.test/a\>b>x</>',"a\0b","<info>abc</info> ","e\u{0301}<info>x</info>","<error>👩‍🌾🇺🇸1️⃣日本語</error> suffix","foo\r\n<info>bar\r\nbaz</info>","a\e[31mbc\e[0m def", "<info>❤\u{FE0F} 👋🏽</info>"];
foreach ($messages as $message) foreach ([0,1,2,3,5,8,12] as $width) $requests[]=request($message,$width,'additional');
$glyphs=['é',"e\u{0301}",'日本語','👨‍👩‍👧‍👦','🇫🇷','1️⃣','👋🏽',"\u{200B}","a\u{034F}","\u{1100}\u{1161}"];
foreach ($glyphs as $glyph) foreach ([1,2,4,7] as $width) foreach ([$glyph.' '.$glyph,'a<info>'.$glyph.'</info> z',"\e[31m".$glyph."\e[0m end"] as $message) $requests[]=request($message,$width,'unicode-width');
$requests[]=request(str_repeat('\\<\\>',5000),0,'escaped-delimiter-stress');
$requests[]=request(str_repeat("\e[31m ",10000).'tail',3,'ansi-whitespace-stress');
foreach (['abc','日本語','<info>a b</info>'] as $message) foreach ([-3,-1] as $width) $requests[]=request($message,$width,'negative-width');
$state=73421; $parts=['a',' ','é',"e\u{0301}",'日','👩‍🌾',"\r\n",'<info>','</>','<comment>','</comment>',"\e[31m",'\\<','❤'];
for($sample=0;$sample<48;$sample++) {
    $message=''; for($part=0;$part<10;$part++) { $state=($state*48271)%2147483647; $message.=$parts[$state%count($parts)]; }
    foreach ([0,1,3,6] as $width) $requests[]=request($message,$width,'deterministic-mixed');
}
$cases=[];
foreach ([AnsiColorMode::Ansi4,AnsiColorMode::Ansi24] as $mode) foreach ([false,true] as $decorated) foreach ([false,true] as $links) foreach ($requests as $request) {
    Terminal::setColorMode($mode); putenv($links ? 'TERMINAL_EMULATOR' : 'TERMINAL_EMULATOR=JetBrains-JediTerm'); putenv('KONSOLE_VERSION'); unset($_SERVER['IDEA_INITIAL_DIRECTORY']);
    $formatter=new OutputFormatter($decorated); $output=null; $error=null;
    try { $output=$formatter->formatAndWrap($request['message'],$request['width']); } catch (Throwable $e) { $error=$e->getMessage(); }
    $cases[]=['message'=>packed($request['message']),'width'=>$request['width'],'origin'=>$request['origin'],'mode'=>$mode->name,'decorated'=>$decorated,'links'=>$links,'output'=>packed($output),'error'=>$error];
}
$programs=[];
foreach ([false,true] as $decorated) {
    Terminal::setColorMode(AnsiColorMode::Ansi4); putenv('TERMINAL_EMULATOR=JetBrains-JediTerm');
    $formatter=new OutputFormatter($decorated); $style=new OutputFormatterStyle('blue'); $steps=[];
    foreach ([['set','Custom'],['format','<CUSTOM>A'],['clone',''],['foreground','red'],['clone-format','B</custom>'],['clone-format','<custom>cloned named style</>'],['format','B</custom>C'],['format','<info>D'],['clone',''],['format','E</>'],['clone-format','F</>'],['get','missing'],['reset',''],['format','plain']] as [$operation,$value]) {
        $output=null; $error=null;
        try { switch($operation) { case 'set': $formatter->setStyle($value,$style); break; case 'foreground': $style->setForeground($value); break; case 'format': $output=$formatter->format($value); break; case 'clone': $clone=clone $formatter; break; case 'clone-format': $output=$clone->format($value); break; case 'get': $formatter->getStyle($value); break; case 'reset': $formatter->getStyleStack()->reset(); break; } } catch(Throwable $e) { $error=$e->getMessage(); }
        $steps[]=compact('operation','value','output','error');
    }
    $programs[]=compact('decorated','steps');
}
file_put_contents($argv[2],json_encode(['reference'=>'Pinned Symfony formatter: literal calls and inline provider inputs from the original test file, extra ANSI/grapheme/width cases, and actual stateful style/clone programs. Large repetitive strings retain lossless gzip encoding.','cases'=>$cases,'programs'=>$programs],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
