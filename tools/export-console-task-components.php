<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP 8.4.29 is required.');
set_error_handler(static function($severity,$message,$file,$line) {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-view-components'];
foreach($spec['runtimeFiles'] as $file=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned component runtime changed: '.$file);
if(hash_file('sha256',$argv[1].'/ComponentsTest.php')!==$spec['files']['tests/Console/View/ComponentsTest.php']) throw new RuntimeException('Original component tests changed.');
use Illuminate\Console\View\Components\Mutators;
class FixedTask extends Illuminate\Console\View\Components\Task {
    public float $elapsed=0;
    protected function runTimeForHumans($startTime,$endTime=null) {return parent::runTimeForHumans(0,$this->elapsed/1000);}
    public function runtime($milliseconds) {return parent::runTimeForHumans(0,$milliseconds/1000);}
}
Symfony\Component\Console\Terminal::setColorMode(Symfony\Component\Console\Output\AnsiColorMode::Ansi4);
putenv('TERMINAL_EMULATOR'); putenv('KONSOLE_VERSION'); putenv('IDEA_INITIAL_DIRECTORY');
$original=Illuminate\Container\Container::getInstance(); $app=new Illuminate\Foundation\Application('/app'); Illuminate\Container\Container::setInstance($app);
$cases=[]; $mutators=[]; $runtimes=[];
$descriptions=['My task.','Import [users]!',"日本 é 😀",'Read /app/file.php:','[nested[inner]tail]?',"line\none.",'',"<info>styled</info> \e[31;42mraw\e[0m",'literal <not a tag> and [item]'];
$emit=function($description,$width,$decorated,$verbosity,$kind,$milliseconds,$minimum=32) use (&$cases) {
    putenv('COLUMNS='.$width); $buffer=new Symfony\Component\Console\Output\BufferedOutput($verbosity,$decorated); $output=new Illuminate\Console\OutputStyle(new Symfony\Component\Console\Input\ArrayInput([]),$buffer);
    $component=new FixedTask($output); $component->elapsed=$milliseconds; $called=0; $error=null;
    $callback=$kind==='none'?null:function() use ($kind,&$called) {$called++; return match($kind) {'success'=>1,'failure'=>2,'skipped'=>3,'false'=>false,'true'=>true,'null'=>null,'string'=>'2','float'=>2.0,'throw'=>throw new RuntimeException('task failed')};};
    try {$component->render($description,$callback,$minimum);} catch(Throwable $failure) {if($failure instanceof ErrorException) throw $failure; $error=$failure->getMessage();}
    $cases[]=compact('description','width','decorated','verbosity','kind','milliseconds','minimum','called','error')+['basePath'=>'/app','output'=>$buffer->fetch(),'newline'=>PHP_EOL,'newLines'=>$output->newLinesWritten(),'newLineWritten'=>$output->newLineWritten()];
};
try {
    $index=0;
    foreach([-1,0,20,80,150,200] as $width) foreach([false,true] as $decorated) foreach([8,16,32,64,128,256] as $verbosity) foreach(['none','success','failure','skipped','false','true','null','string','float','throw'] as $kind) {
        $emit($descriptions[$index++%count($descriptions)],$width,$decorated,$verbosity,$kind,1234.567);
    }
    foreach($descriptions as $description) foreach([10,80] as $width) foreach([false,true] as $decorated) foreach([0,1000,1001,123456789] as $milliseconds) $emit($description,$width,$decorated,32,'success',$milliseconds);
    foreach([false,true] as $decorated) foreach([8,16,32,64,128,256] as $verbosity) foreach([16,32,64,128,256] as $minimum) $emit('Explicit verbosity.',80,$decorated,$verbosity,'success',2.5,$minimum);
    foreach([null,'','/app','C:\\app'] as $basePath) {
        if($basePath===null) Illuminate\Container\Container::setInstance(new Illuminate\Container\Container);
        else {$app->setBasePath($basePath); Illuminate\Container\Container::setInstance($app);}
        foreach([null,false,true,0,1,2.5,'','word','word.','word?!','word:','word ',"[one]\n[] [nested[inner]]",'/app/a /app/b C:\\app/file','/app/app/file','C:\\app/file C:\\app\\file'] as $value) {
            $warnings=[];
            set_error_handler(static function($severity,$message,$file) use (&$warnings) {
                if($severity!==E_DEPRECATED || $message!=='str_replace(): Passing null to parameter #3 ($subject) of type array|string is deprecated' || basename($file)!=='EnsureRelativePaths.php') throw new ErrorException($message,0,$severity,$file);
                $warnings[]=$message; return true;
            });
            try {$relative=(new Mutators\EnsureRelativePaths)($value);} finally {restore_error_handler();}
            $mutators[]=compact('value','basePath','relative','warnings')+['highlight'=>(new Mutators\EnsureDynamicContentIsHighlighted)($value),'noPunctuation'=>(new Mutators\EnsureNoPunctuation)($value),'punctuation'=>(new Mutators\EnsurePunctuation)($value)];
        }
    }
    $probe=new FixedTask(new Symfony\Component\Console\Output\BufferedOutput);
    foreach([-12.345,-0.005,-0.001,0,0.005,0.015,1.005,999.995,1000,1000.001,1001,1234.567,61001,3661001,86461001,2419200000,4838400000,29030400000,58060861000] as $milliseconds) $runtimes[]=['milliseconds'=>$milliseconds,'text'=>$probe->runtime($milliseconds)];
    file_put_contents($argv[2],json_encode(compact('cases','mutators','runtimes'),JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR|JSON_PRESERVE_ZERO_FRACTION)."\n");
} finally {Illuminate\Container\Container::setInstance($original); restore_error_handler();}
