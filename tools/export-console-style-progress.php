<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['console-style-progress'];
if(hash_file('sha256',$argv[1].'/SymfonyStyleTest.php')!==$spec['files']['Tests/Style/SymfonyStyleTest.php']) throw new RuntimeException('Original style tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned progress runtime changed: '.$path);
use Symfony\Component\Console\Helper\ProgressBar;
use Symfony\Component\Console\Output\{StreamOutput,ConsoleOutput};
Symfony\Component\Console\Terminal::setColorMode(Symfony\Component\Console\Output\AnsiColorMode::Ansi4);
putenv('COLUMNS=80');putenv('TERM_PROGRAM');putenv('TERMINAL_EMULATOR');putenv('KONSOLE_VERSION');putenv('IDEA_INITIAL_DIRECTORY');
class FixtureProgressStyle extends Illuminate\Console\OutputStyle {
    public ?ProgressBar $last=null;
    public function createProgressBar(int $max=0,?string $format=null):ProgressBar {
        $bar=parent::createProgressBar($max,$format);$bar->minSecondsBetweenRedraws(0);$bar->maxSecondsBetweenRedraws(0);$bar->setRedrawFrequency(1);
        foreach(['elapsed'=>'1 s','remaining'=>'2 s','estimated'=>'3 s','memory'=>'16.0 MiB'] as $name=>$value)$bar->setPlaceholderFormatter($name,static fn()=>$value);
        return $this->last=$bar;
    }
}
$cases=[];
$emit=static function(string $kind,int $maximum,?string $format,bool $decorated,int $verbosity,bool $channel,bool $hyper,bool $generator=false,int $size=3,bool $partial=false)use(&$cases) {
    putenv($hyper?'TERM_PROGRAM=Hyper':'TERM_PROGRAM');
    $stdout=fopen('php://memory','w+');$stderr=fopen('php://memory','w+');
    $buffer=$channel?new ConsoleOutput($verbosity,$decorated):new StreamOutput($stdout,$verbosity,$decorated);
    if($channel){$property=new ReflectionProperty(StreamOutput::class,'stream');$property->setValue($buffer,$stdout);$property->setValue($buffer->getErrorOutput(),$stderr);}
    $io=new FixtureProgressStyle(new Symfony\Component\Console\Input\ArrayInput([]),$buffer);$frames=[];$iterator=null;$direct=null;$begun=false;
    $capture=static function(string $action,?string $error=null,$value=null)use(&$frames,$stdout,$stderr,$io){
        rewind($stdout);$out=stream_get_contents($stdout);ftruncate($stdout,0);rewind($stdout);rewind($stderr);$err=stream_get_contents($stderr);ftruncate($stderr,0);rewind($stderr);
        $bar=$io->last;$state=$bar?['progress'=>$bar->getProgress(),'maximum'=>$bar->getMaxSteps(),'percent'=>$bar->getProgressPercent(),'bar'=>$bar->getBarCharacter(),'empty'=>$bar->getEmptyBarCharacter(),'cursor'=>$bar->getProgressCharacter()]:null;
        $frames[]=compact('action','error','value','out','err','state')+['count'=>$io->newLinesWritten(),'written'=>$io->newLineWritten()];
    };
    $capture('initial');
    if($kind==='manual')$actions=['advance','finish','start','advance','start','advance','finish','advance','finish'];
    elseif($kind==='direct')$actions=['create','directStart','directAdvance','directFinish'];
    else $actions=['iterate','move','move','move','move','disposeIterator'];
    foreach($actions as $action){$error=null;$value=null;try{switch($action){
        case 'start':$io->progressStart($maximum,$format);break;
        case 'advance':$io->progressAdvance(1);break;
        case 'finish':$io->progressFinish();break;
        case 'create':$direct=$io->createProgressBar($maximum,$format);break;
        case 'directStart':$direct->start();break;
        case 'directAdvance':$direct->advance();break;
        case 'directFinish':$direct->finish();break;
        case 'iterate':
            $values=$size?range(1,$size):[];if($generator)$values=(static function()use($values){foreach($values as $item)yield $item;})();
            $iterator=$io->progressIterate($values,$maximum===-1?null:$maximum,$format);
            break;
        case 'move':if($iterator!==null){if($begun)$iterator->next();else{$iterator->rewind();$begun=true;}if(!$iterator->valid())$value=['valid'=>false];else{$value=['valid'=>true,'key'=>$iterator->key(),'value'=>$iterator->current()];}}break;
        case 'disposeIterator':unset($iterator);$iterator=null;gc_collect_cycles();break;
    }}catch(Throwable $failure){$error=$failure->getMessage();}$capture($action,$error,$value);if($partial&&$action==='move'){unset($iterator);$iterator=null;gc_collect_cycles();$capture('disposeIterator');break;}}
    fclose($stdout);fclose($stderr);
    $cases[]=compact('kind','maximum','format','decorated','verbosity','channel','hyper','generator','size','partial','frames')+['shaded'=>PHP_OS_FAMILY!=='Windows'||$hyper,'newline'=>PHP_EOL];
};
foreach(['manual','direct'] as $kind)foreach([0,3] as $max)foreach([null,' %current%/%max% [%bar%] %memory%'] as $format)foreach([false,true] as $decorated)foreach([8,16,32,64,128,256] as $verbosity)foreach([false,true] as $channel)foreach([false,true] as $hyper)$emit($kind,$max,$format,$decorated,$verbosity,$channel,$hyper);
foreach([false,true] as $generator)foreach([0,1,3] as $size)foreach([-1,0,5] as $max)foreach([false,true] as $partial)foreach([false,true] as $decorated)$emit('iterate',$max,' %current%/%max% [%bar%]',$decorated,32,false,false,$generator,$size,$partial);
file_put_contents($argv[2],json_encode(['reference'=>'Pinned style progress helpers with zero redraw intervals and deterministic placeholder callbacks.','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
