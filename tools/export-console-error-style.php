<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['console-error-style'];
if(hash_file('sha256',$argv[1].'/SymfonyStyleTest.php')!==$spec['files']['Tests/Style/SymfonyStyleTest.php']) throw new RuntimeException('Original style tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned error-style runtime changed: '.$path);
use Symfony\Component\Console\Output\{StreamOutput,ConsoleOutput};
use Illuminate\Console\OutputStyle;
Symfony\Component\Console\Terminal::setColorMode(Symfony\Component\Console\Output\AnsiColorMode::Ansi4);
putenv('COLUMNS=80');putenv('TERMINAL_EMULATOR');putenv('KONSOLE_VERSION');putenv('IDEA_INITIAL_DIRECTORY');
$cases=[];
foreach(['plain','console','nested'] as $kind) foreach([false,true] as $decorated) foreach([8,16,32,64,128,256] as $verbosity) foreach(['write','text','error','table'] as $operation) {
    $stdout=fopen('php://memory','w+');$stderr=fopen('php://memory','w+');
    $buffer=$kind==='plain'?new StreamOutput($stdout,$verbosity,$decorated):new ConsoleOutput($verbosity,$decorated);
    if($kind!=='plain') {$property=new ReflectionProperty(StreamOutput::class,'stream');$property->setValue($buffer,$stdout);$property->setValue($buffer->getErrorOutput(),$stderr);$buffer->getErrorOutput()->setVerbosity(64);$buffer->getErrorOutput()->setDecorated(!$decorated);}
    $input=new Symfony\Component\Console\Input\ArrayInput([]);
    $inner=$kind==='nested'?new OutputStyle($input,$buffer):$buffer;
    $parent=new OutputStyle($input,$inner);$parent->write('prefix');
    $error=$parent->getErrorStyle();$second=$parent->getErrorStyle();
    $perform=static function($style) use($operation): void {match($operation) {'write'=>$style->write('<info>diagnostic</info>'),'text'=>$style->text('diagnostic'),'error'=>$style->error('diagnostic'),'table'=>$style->table(['Name'],[['diagnostic']])};};
    $perform($error);$perform($second);$parent->text('after');
    // Metadata changes are live on the selected underlying output.
    $error->setVerbosity(256);$error->setDecorated(false);$second->writeln('<info>debug</info>',256);$parent->writeln('<info>normal</info>');
    rewind($stdout);rewind($stderr);
    $cases[]=['kind'=>$kind,'decorated'=>$decorated,'verbosity'=>$verbosity,'operation'=>$operation,'newline'=>PHP_EOL,'out'=>stream_get_contents($stdout),'err'=>stream_get_contents($stderr),'parentVerbosity'=>$parent->getVerbosity(),'parentDecorated'=>$parent->isDecorated(),'errorVerbosity'=>$second->getVerbosity(),'errorDecorated'=>$second->isDecorated()];
    fclose($stdout);fclose($stderr);
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
