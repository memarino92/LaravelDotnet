<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['console-progress-indicator'];
if(hash_file('sha256',$argv[1].'/ProgressIndicatorTest.php')!==$spec['files']['Tests/Helper/ProgressIndicatorTest.php']) throw new RuntimeException('Original indicator tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned indicator runtime changed: '.$path);
// Substitute only the runtime clock/memory dependencies, leaving the helper unchanged.
eval('namespace Symfony\Component\Console\Helper; function time(): int { return intdiv($GLOBALS["indicatorMilliseconds"],1000); } function microtime(bool $float=false): float { return $GLOBALS["indicatorMilliseconds"]/1000; } function memory_get_usage(bool $real=false): int { return 16777216; }');
use Symfony\Component\Console\Helper\ProgressIndicator;
use Symfony\Component\Console\Output\{StreamOutput,ConsoleOutput};
Symfony\Component\Console\Terminal::setColorMode(Symfony\Component\Console\Output\AnsiColorMode::Ansi4);
putenv('COLUMNS=80');putenv('TERMINAL_EMULATOR');putenv('KONSOLE_VERSION');putenv('IDEA_INITIAL_DIRECTORY');
$cases=[];
$emit=static function(string $kind,bool $decorated,int $verbosity,?string $format=null,int $interval=100,?array $values=null,?string $finished=null)use(&$cases):void {
    $GLOBALS['indicatorMilliseconds']=1000000;$stdout=fopen('php://memory','w+');$stderr=fopen('php://memory','w+');
    $buffer=$kind==='plain'?new StreamOutput($stdout,$verbosity,$decorated):new ConsoleOutput($verbosity,$decorated);
    if($kind!=='plain') {$property=new ReflectionProperty(StreamOutput::class,'stream');$property->setValue($buffer,$stdout);$property->setValue($buffer->getErrorOutput(),$stderr);}
    $output=$kind==='section'?$buffer->section():$buffer;
    $indicator=new ProgressIndicator($output,$format,$interval,$values,$finished);$frames=[];
    $steps=[['set','before'],['advance'],['finish','before'],['start','Starting...'],['start','duplicate'],['advance'],['time',49],['advance'],['time',100],['advance'],['set','Working...'],['time',101],['advance'],['time',2500],['advance'],['time',2600],['advance'],['time',2700],['advance'],['time',2800],['advance'],['set',"First\n<info>Second</info>"],['set',null],['finish','Done...','❌'],['set',null],['advance'],['finish','again'],['start','Starting again'],['time',2900],['advance'],['finish','Finished again']];
    foreach($steps as $step) {
        $error=null;try{switch($step[0]){case 'set':$indicator->setMessage($step[1]);break;case 'time':$GLOBALS['indicatorMilliseconds']=1000000+$step[1];break;case 'advance':$indicator->advance();break;case 'start':$indicator->start($step[1]);break;case 'finish':$indicator->finish($step[1],$step[2]??null);break;}}catch(Throwable $failure){$error=$failure->getMessage();}
        rewind($stdout);rewind($stderr);$frames[]=['step'=>$step,'out'=>stream_get_contents($stdout),'err'=>stream_get_contents($stderr),'error'=>$error];ftruncate($stdout,0);rewind($stdout);ftruncate($stderr,0);rewind($stderr);
    }
    $cases[]=['kind'=>$kind,'decorated'=>$decorated,'verbosity'=>$verbosity,'format'=>$format,'interval'=>$interval,'values'=>$values,'finished'=>$finished,'newline'=>PHP_EOL,'frames'=>$frames];fclose($stdout);fclose($stderr);
};
foreach(['plain','console','section'] as $kind) foreach([false,true] as $decorated) foreach([8,16,32,64,128,256] as $verbosity) foreach([null,'normal','normal_no_ansi','verbose','very_verbose','debug','literal %message%'] as $format) $emit($kind,$decorated,$verbosity,$format);
foreach(['plain','section'] as $kind) foreach([false,true] as $decorated) foreach([-1,0,100] as $interval) $emit($kind,$decorated,32,null,$interval,['a','b','c'],'✅');
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
