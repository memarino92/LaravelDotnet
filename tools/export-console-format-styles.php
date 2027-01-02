<?php
require $argv[3];
if (PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$suites=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR);
foreach (['console-color','console-format-style'] as $suite) {
    foreach ($suites[$suite]['runtimeFiles'] as $file=>$hash) if (hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned style source changed: '.$file);
    foreach ($suites[$suite]['files'] as $file=>$hash) if (hash_file('sha256',$argv[1].'/'.basename($file))!==$hash) throw new RuntimeException('Original style test changed.');
}
use Symfony\Component\Console\Terminal;
use Symfony\Component\Console\Output\AnsiColorMode;
use Symfony\Component\Console\Formatter\OutputFormatterStyle;
$cases=[];
$colors=[null,'','0','black','red','green','yellow','blue','magenta','cyan','white','default','gray','bright-red','bright-green','bright-yellow','bright-blue','bright-magenta','bright-cyan','bright-white','#123','#123456','#f#f#f','RED','bad','#12','#gggggg'];
foreach (AnsiColorMode::cases() as $mode) foreach ($colors as $foreground) foreach ([null,'blue','default','#fff'] as $background) foreach ([[],['bold'],['bold','underscore'],['bold','bold','blink'],['conceal','reverse'],['bad']] as $options) {
    Terminal::setColorMode($mode); $result=null; $error=null;
    try { $result=(new OutputFormatterStyle($foreground,$background,$options))->apply("A\nβ\\\0"); } catch (Throwable $e) { $error=$e->getMessage(); }
    $cases[]=compact('foreground','background','options','result','error')+['mode'=>$mode->name];
}
$hexes=[]; for($gray=0;$gray<256;$gray++) $hexes[sprintf('#%02x%02x%02x',$gray,$gray,$gray)]=true;
foreach ([0,7,8,127,128,248,249,255] as $r) foreach ([0,7,8,127,128,248,249,255] as $g) foreach ([0,7,8,127,128,248,249,255] as $b) $hexes[sprintf('#%02x%02x%02x',$r,$g,$b)]=true;
foreach (['abc','ABC','#123','#f#f#f','#','#12','#xyz','#1234567',''] as $hex) $hexes[$hex]=true;
$conversions=[];
foreach (AnsiColorMode::cases() as $mode) foreach (array_keys($hexes) as $hex) {
    $result=null; $error=null; try { $result=$mode->convertFromHexToAnsiColorCode($hex); } catch (Throwable $e) { $error=$e->getMessage(); }
    $conversions[]=compact('hex','result','error')+['mode'=>$mode->name];
}
$mutations=[];
foreach (AnsiColorMode::cases() as $mode) foreach ([false,true] as $links) {
    Terminal::setColorMode($mode); putenv($links ? 'TERMINAL_EMULATOR' : 'TERMINAL_EMULATOR=JetBrains-JediTerm'); putenv('KONSOLE_VERSION'); unset($_SERVER['IDEA_INITIAL_DIRECTORY']);
    $style=new OutputFormatterStyle('red',null,['bold']); $steps=[];
    foreach ([['foreground','blue'],['background','#abc'],['option','blink'],['option','bold'],['unset','bold'],['foreground','bad'],['options',['bad']],['background',null],['options',['underscore','reverse']],['href','https://example.test/a?x=1&y=2'],['option','conceal'],['options',[]]] as [$operation,$value]) {
        $error=null; try { match($operation) { 'foreground'=>$style->setForeground($value),'background'=>$style->setBackground($value),'option'=>$style->setOption($value),'unset'=>$style->unsetOption($value),'options'=>$style->setOptions($value),'href'=>$style->setHref($value) }; } catch (Throwable $e) { $error=$e->getMessage(); }
        $steps[]=compact('operation','value','error')+['result'=>$style->apply('text')];
    }
    $mutations[]=compact('links','steps')+['mode'=>$mode->name];
}
$environment=[];
foreach ([[],['COLORTERM'=>'TRUECOLOR','TERM'=>'256color'],['COLORTERM'=>'256color','TERM'=>'truecolor'],['TERM'=>'truecolor'],['TERMINAL_EMULATOR'=>'JetBrains-JediTerm'],['KONSOLE_VERSION'=>'201100'],['KONSOLE_VERSION'=>'201101'],['KONSOLE_VERSION'=>'201101extra'],['KONSOLE_VERSION'=>'0'],['IDEA_INITIAL_DIRECTORY'=>'/tmp']] as $variables) {
    foreach (['COLORTERM','TERM','TERMINAL_EMULATOR','KONSOLE_VERSION','IDEA_INITIAL_DIRECTORY'] as $name) { putenv($name); unset($_SERVER[$name]); }
    foreach ($variables as $name=>$value) { putenv($name.'='.$value); $_SERVER[$name]=$value; }
    Terminal::setColorMode(null); $style=new OutputFormatterStyle('#123'); $style->setHref('url'); $output=$style->apply('X'); $mode=Terminal::getColorMode()->name;
    putenv('TERMINAL_EMULATOR=JetBrains-JediTerm'); $sticky=$style->apply('X');
    $environment[]=compact('variables','mode','output','sticky');
}
file_put_contents($argv[2],json_encode(['reference'=>'Pinned Symfony Console Color, AnsiColorMode and OutputFormatterStyle used by Laravel: named/RGB styles, all grayscale values, RGB threshold grid, invalid mutations, hyperlink controls and default environment detection.','cases'=>$cases,'conversions'=>$conversions,'mutations'=>$mutations,'environment'=>$environment],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
